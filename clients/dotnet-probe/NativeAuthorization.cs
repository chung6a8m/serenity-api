using System.Buffers.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Duende.IdentityModel.Client;
using SerenityApi.Sdk;

namespace SerenityApi.DotnetProbe;

internal sealed class NativeAuthorizationException(string message) : Exception(message);

internal static class NativeAuthorization
{
    private const string ClientId = "sapi-dotnet-probe";
    private const string CallbackOrigin = "http://127.0.0.1:4174";
    private const string RedirectUri = CallbackOrigin + "/callback";

    internal static bool UsesPrivateBrowserPipe =>
        Environment.GetEnvironmentVariable("SAPI_PROBE_BROWSER_STDIO") == "1" && Console.IsOutputRedirected;

    internal static HttpClient CreateClient(Uri authority) =>
        new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = authority,
            Timeout = TimeSpan.FromSeconds(10)
        };

    internal static async Task<TokenSet> SignInAsync(HttpClient http, Uri authority, bool write)
    {
        using var callbackTimeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var state = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var scope = write ? "warehouse.read warehouse.write offline_access" : "warehouse.read offline_access";
        var code = await GetCode(authority, scope, state, challenge, callbackTimeout.Token);

        return ReadTokenSet(await http.RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
        {
            Address = new Uri(authority, "/connect/token").AbsoluteUri,
            ClientId = ClientId,
            ClientCredentialStyle = ClientCredentialStyle.PostBody,
            Code = code,
            CodeVerifier = verifier,
            RedirectUri = RedirectUri
        }));
    }

    internal static async Task<TokenSet> RotateAsync(HttpClient http, Uri authority, string previous,
        WindowsRefreshTokenStore? store)
    {
        // Once sent, this refresh credential may be consumed even if no response arrives.
        store?.Clear();
        var replacement = ReadTokenSet(await http.RequestRefreshTokenAsync(new RefreshTokenRequest
        {
            Address = new Uri(authority, "/connect/token").AbsoluteUri,
            ClientId = ClientId,
            ClientCredentialStyle = ClientCredentialStyle.PostBody,
            RefreshToken = previous
        }));
        if (string.Equals(previous, replacement.RefreshToken, StringComparison.Ordinal))
            throw new ReauthenticationRequiredException();
        store?.Save(replacement.RefreshToken);
        return replacement;
    }

    private static async Task<string> GetCode(Uri authority, string scope, string state, string challenge, CancellationToken cancellationToken)
    {
        var accepted = 0;
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(CallbackOrigin);
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (context.Request.Host != new HostString("127.0.0.1", 4174))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            await next(context);
        });
        app.MapGet("/callback", (HttpContext context) =>
        {
            var query = context.Request.Query;
            if (query["state"].Count != 1 || !string.Equals(query["state"][0], state, StringComparison.Ordinal))
                return Results.BadRequest("Authorization callback state did not match.");

            if (Interlocked.Exchange(ref accepted, 1) != 0)
                return Results.BadRequest("Authorization callback already received.");

            var response = new AuthorizeResponse(context.Request.QueryString.Value!);
            if (response.IsError || query["code"].Count != 1 || string.IsNullOrEmpty(response.Code))
            {
                context.Response.OnCompleted(() =>
                {
                    received.TrySetException(new ReauthenticationRequiredException());
                    return Task.CompletedTask;
                });
                return Results.Redirect("/complete");
            }

            context.Response.OnCompleted(() =>
            {
                received.TrySetResult(response.Code);
                return Task.CompletedTask;
            });
            return Results.Redirect("/complete");
        });
        app.MapGet("/complete", () => Results.Text("Authorization callback received. Return to the .NET probe."));
        try
        {
            await app.StartAsync(cancellationToken);
        }
        catch (IOException)
        {
            throw new NativeAuthorizationException("Could not open the loopback callback on port 4174. Free the port and enter signin.");
        }

        var authorize = new RequestUrl(new Uri(authority, "/connect/authorize").AbsoluteUri).CreateAuthorizeUrl(
            clientId: ClientId, responseType: "code", scope: scope, redirectUri: RedirectUri,
            state: state, codeChallenge: challenge, codeChallengeMethod: "S256", prompt: "login");
        if (UsesPrivateBrowserPipe)
        {
            // The E2E driver consumes this launch URI on a private pipe and never writes it to evidence.
            Console.WriteLine($"AUTHORIZE {authorize}");
        }
        else
        {
            Console.WriteLine("Sign in using the synthetic account for this probe mode, then grant access.");
            try
            {
                using var browser = Process.Start(new ProcessStartInfo(authorize) { UseShellExecute = true });
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                throw new NativeAuthorizationException("Could not open the system browser. Check your browser settings and enter signin.");
            }
        }
        try
        {
            return await received.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new NativeAuthorizationException("Browser sign-in timed out. Enter signin to start again.");
        }
    }

    private static TokenSet ReadTokenSet(TokenResponse response)
    {
        if (response.IsError || !string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(response.AccessToken) || string.IsNullOrEmpty(response.RefreshToken) ||
            response.ExpiresIn <= 0)
            throw new ReauthenticationRequiredException();
        return new TokenSet(response.AccessToken, response.RefreshToken, TimeSpan.FromSeconds(response.ExpiresIn));
    }
}
