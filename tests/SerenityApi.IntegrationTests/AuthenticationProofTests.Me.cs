using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using Xunit;

namespace SerenityApi.IntegrationTests;

public sealed partial class AuthenticationProofTests
{
    private const string MePath = "/api/v1/me";

    [Fact]
    public async Task MeReturnsCurrentProfileAndEffectivePublicPermissions()
    {
        var user = await CreateUser("me", allowRead: true);
        using var browser = fixture.CreateClient();
        using var api = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);

        using (var initial = await GetMe(api, token))
            await AssertMe(initial, user.Username, ["Warehouse:Read"]);

        const string currentDisplayName = "Updated display name";
        await using var sql = await OpenSql();
        using (var command = sql.CreateCommand())
        {
            command.CommandText = "UPDATE dbo.Users SET DisplayName = @displayName WHERE UserId = @id;";
            command.Parameters.AddWithValue("@id", user.Id);
            command.Parameters.AddWithValue("@displayName", currentDisplayName);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancellation));
        }
        await ChangePermission(sql,
            "UPDATE dbo.UserPermissions SET Granted = 0 WHERE UserId = @user AND PermissionKey = 'Warehouse:Read';",
            user.Id, roleId: 0);

        using var updated = await GetMe(api, token);
        await AssertMe(updated, currentDisplayName, []);

        async Task AssertMe(HttpResponseMessage response, string displayName, string[] permissions)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using var body = await ReadJson(response);
            var profile = body.RootElement;
            Assert.Equal(3, profile.EnumerateObject().Count());
            Assert.Equal(user.Id.ToString(CultureInfo.InvariantCulture), profile.GetProperty("Subject").GetString());
            Assert.Equal(displayName, profile.GetProperty("DisplayName").GetString());
            Assert.Equal(permissions, profile.GetProperty("Permissions").EnumerateArray().Select(x => x.GetString()));
        }
    }

    [Fact]
    public async Task MeRequiresBearerAndAllowsTheRegisteredBrowserOrigin()
    {
        var user = await CreateUser("me-cookie", allowRead: false);
        using var browser = fixture.CreateClient();
        using var api = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);

        using var cookieOnly = await GetMe(browser);
        await AssertBearerChallenge(cookieOnly);
        using var anonymous = await GetMe(api);
        await AssertBearerChallenge(anonymous);

        using var preflight = new HttpRequestMessage(HttpMethod.Options, MePath);
        preflight.Headers.Add("Origin", WebProbeOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "Authorization");
        using var allowed = await api.SendAsync(preflight, Cancellation);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal(WebProbeOrigin, Assert.Single(allowed.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(allowed.Headers.Contains("Access-Control-Allow-Credentials"));

        using var authenticated = await GetMe(api, token, WebProbeOrigin);
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
        Assert.Equal(WebProbeOrigin, Assert.Single(authenticated.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(authenticated.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task MeChallengesAsInvalidTokenWhenAccountIsDeactivatedAfterAuthentication()
    {
        var user = await CreateUser("me-revision-race", allowRead: true);
        using var browser = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);
        await using var host = fixture.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<MvcOptions>(options => options.Filters.Add(new BeforeMeAction(async () =>
            {
                await using var sql = await OpenSql();
                using var command = sql.CreateCommand();
                command.CommandText = "UPDATE dbo.Users SET IsActive = 0 WHERE UserId = @id;";
                command.Parameters.AddWithValue("@id", user.Id);
                Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancellation));
            })))));
        using var api = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        using var response = await GetMe(api, token);
        await AssertBearerChallenge(response);
        Assert.Contains("error=\"invalid_token\"", Assert.Single(response.Headers.WwwAuthenticate).Parameter);
    }

    private sealed class BeforeMeAction(Func<Task> beforeAction) : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.HttpContext.Request.Path.Equals(MePath, StringComparison.OrdinalIgnoreCase))
                await beforeAction();

            await next();
        }
    }

    private static async Task<HttpResponseMessage> GetMe(HttpClient client, string? token = null, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, MePath);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return await client.SendAsync(request, Cancellation);
    }
}
