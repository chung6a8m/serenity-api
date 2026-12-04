using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SerenityApi.DotnetProbe;
using SerenityApi.Sdk;
using Xunit;

namespace SerenityApi.SdkTests;

public sealed class NativeProbeTests
{
    [Fact]
    public async Task LostRotationResponseDiscardsFamilyAndNeverSubmitsOldTokenAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null);
        var directory = Directory.CreateTempSubdirectory("sapi-native-test-");
        try
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
            await using var app = builder.Build();
            var requests = 0;
            string? consumed = null;
            var oldTokenOnDiskAtRotation = true;
            var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var disconnect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            app.MapPost("/connect/token", async (HttpContext context) =>
            {
                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                consumed = form["refresh_token"];
                Interlocked.Increment(ref requests);
                oldTokenOnDiskAtRotation = directory.GetFiles("*.dpapi").Length != 0;
                received.TrySetResult();
                await disconnect.Task.WaitAsync(context.RequestAborted);
                context.Abort();
            });
            await app.StartAsync(cancellationToken);
            var authority = new Uri(Assert.Single(app.Urls));
            using var store = OperatingSystem.IsWindows() ? WindowsRefreshTokenStore.Open(directory.FullName, authority) : null;
            var initial = new TokenSet("fixture-access", "fixture-old-refresh", TimeSpan.FromSeconds(1));
            store?.Save(initial.RefreshToken);
            if (store is not null)
            {
                Assert.Equal(initial.RefreshToken, store.Read());
                Assert.DoesNotContain("fixture-old-refresh", System.Text.Encoding.UTF8.GetString(
                    await File.ReadAllBytesAsync(Assert.Single(directory.GetFiles("*.dpapi")).FullName, cancellationToken)));
                Assert.Throws<IOException>(() =>
                {
                    using var contender = WindowsRefreshTokenStore.Open(directory.FullName, authority);
                });
            }

            using var http = new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, presented, _, _) => certificate.Thumbprint == presented?.Thumbprint
            });
            var lifecycle = new RefreshSession(initial, token => NativeAuthorization.RotateAsync(http, authority, token, store));
            var first = lifecycle.GetAccessTokenAsync(cancellationToken).AsTask();
            await received.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            var second = lifecycle.GetAccessTokenAsync(cancellationToken).AsTask();
            disconnect.SetResult();
            await Assert.ThrowsAsync<ReauthenticationRequiredException>(() => first);
            await Assert.ThrowsAsync<ReauthenticationRequiredException>(() => second);
            await Assert.ThrowsAsync<ReauthenticationRequiredException>(() => lifecycle.GetAccessTokenAsync(cancellationToken).AsTask());
            Assert.Equal(initial.RefreshToken, consumed);
            Assert.Equal(1, requests);
            Assert.False(oldTokenOnDiskAtRotation);
            Assert.Null(store?.Read());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
