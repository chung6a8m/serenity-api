using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using OpenIddict.Abstractions;
using Xunit;

namespace SerenityApi.IntegrationTests;

public sealed partial class AuthenticationProofTests
{
    private const string LegacyAntiforgeryHeader = "X-CSRF-SKIP";
    private const string OtherBrowserOrigin = "https://other.example.test";

    [Fact]
    public async Task LegacyAntiforgeryHeaderDoesNotExemptLoginConsentOrLogout()
    {
        const string logoutPath = "/Account/Logout";
        var reader = await CreateUser("csrf-header", allowRead: true);
        var authorization = AuthorizationRequest.Create();
        using var browser = fixture.CreateClient();
        using var api = fixture.CreateClient();

        var loginUrl = await GetLoginUrl(browser, authorization);
        using var loginPage = await browser.GetAsync(loginUrl, Cancellation);
        var loginForm = await ReadForm(loginPage);
        foreach (var (header, csrf) in new[] { ("true", (string?)null), ("True", "invalid-antiforgery-token"), ("1", null) })
        {
            browser.DefaultRequestHeaders.Add(LegacyAntiforgeryHeader, header);
            using var rejected = await SubmitLogin(browser, reader, loginForm["ReturnUrl"], csrf);
            browser.DefaultRequestHeaders.Remove(LegacyAntiforgeryHeader);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.False(rejected.Headers.Contains("Set-Cookie"));
            Assert.Null(rejected.Headers.Location);
        }
        await GetLoginUrl(browser, authorization);

        using var signedIn = await SubmitLogin(browser, reader, loginForm["ReturnUrl"], loginForm[AntiforgeryField]);
        AssertLocalRedirect(signedIn, authorization.Path);
        using var consentPage = await browser.GetAsync(authorization.Path, Cancellation);
        var consentForm = await ReadForm(consentPage);
        foreach (var (header, csrf) in new[] { ("true", (string?)null), ("TRUE", "invalid-antiforgery-token") })
        {
            browser.DefaultRequestHeaders.Add(LegacyAntiforgeryHeader, header);
            using var rejected = await SubmitConsent(browser, consentForm, csrf);
            browser.DefaultRequestHeaders.Remove(LegacyAntiforgeryHeader);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Null(rejected.Headers.Location);
        }

        var beforeConsent = await ReadStoreState(reader.Id);
        Assert.Equal(0, beforeConsent.AuthorizationsForUser);
        Assert.Equal(0, beforeConsent.ValidAccessTokensForUser);
        using var consent = await SubmitConsent(browser, consentForm, consentForm[AntiforgeryField]);
        var code = ReadAuthorizationCode(consent, authorization);
        using var exchange = await ExchangeCode(api, code, authorization.Verifier);
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        var access = await ReadAccessToken(exchange);

        using var logoutPage = await browser.GetAsync(logoutPath, Cancellation);
        var logoutForm = await ReadForm(logoutPage);
        foreach (var (header, csrf) in new[] { ("true", (string?)null), ("TRUE", "invalid-antiforgery-token") })
        {
            browser.DefaultRequestHeaders.Add(LegacyAntiforgeryHeader, header);
            using var rejected = await PostForm(browser, logoutPath, [], AntiforgeryField, csrf);
            browser.DefaultRequestHeaders.Remove(LegacyAntiforgeryHeader);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.False(rejected.Headers.Contains("Set-Cookie"));
            Assert.Null(rejected.Headers.Location);
        }
        using var retained = await List(api, access);
        await AssertWarehouseResult(retained, reader);

        using var logout = await PostForm(browser, logoutPath, logoutForm, AntiforgeryField, null);
        AssertLocalRedirect(logout, LoginPath);
        using var revoked = await List(api, access);
        await AssertBearerChallenge(revoked);
    }

    [Fact]
    public async Task WarehouseCorsDoesNotChangeBearerOrPermissionRequirements()
    {
        var reader = await CreateUser("cors-reader", allowRead: true);
        var nonReader = await CreateUser("cors-non-reader", allowRead: false);
        using var readerBrowser = fixture.CreateClient();
        using var nonReaderBrowser = fixture.CreateClient();
        using var api = fixture.CreateClient();
        var allowedToken = await GrantAccessToken(readerBrowser, reader);
        var deniedToken = await GrantAccessToken(nonReaderBrowser, nonReader);

        using var allowed = await ReadWarehouseFromOrigin(api, WebProbeOrigin, allowedToken);
        await AssertWarehouseResult(allowed, reader);
        AssertCorsOrigin(allowed, WebProbeOrigin);

        using var otherOrigin = await ReadWarehouseFromOrigin(api, OtherBrowserOrigin, allowedToken);
        await AssertWarehouseResult(otherOrigin, reader);
        AssertCorsOrigin(otherOrigin, null);

        using var anonymous = await ReadWarehouseFromOrigin(api, OtherBrowserOrigin, null);
        await AssertBearerChallenge(anonymous);
        AssertCorsOrigin(anonymous, null);

        using var direct = await List(api, deniedToken);
        Assert.Equal(HttpStatusCode.Forbidden, direct.StatusCode);
        using var denial = await ReadJson(direct);
        Assert.Equal("AccessDenied", denial.RootElement.GetProperty("Error").GetProperty("Code").GetString());
        AssertCorsOrigin(direct, null);
    }

    [Theory]
    [InlineData(WebProbeOrigin, true)]
    [InlineData(OtherBrowserOrigin, false)]
    public async Task TokenCorsPreservesOAuthErrorBody(string origin, bool allowed)
    {
        using var api = fixture.CreateClient();
        api.DefaultRequestHeaders.Add("Origin", origin);
        using var response = await PostForm(api, TokenPath, new Dictionary<string, string>
        {
            ["client_id"] = WebProbeId,
            ["grant_type"] = "password"
        }, "scope", "warehouse.read");

        await AssertTokenError(response, OpenIddictConstants.Errors.UnsupportedGrantType);
        using var error = await ReadJson(response);
        Assert.False(error.RootElement.TryGetProperty("Error", out _));
        AssertCorsOrigin(response, allowed ? origin : null);

        using var login = await api.GetAsync(LoginPath, Cancellation);
        _ = await ReadForm(login);
        AssertCorsOrigin(login, null);
    }

    private static async Task<HttpResponseMessage> ReadWarehouseFromOrigin(HttpClient client, string origin, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, WarehouseList) { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Origin", origin);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, Cancellation);
    }

    private static void AssertCorsOrigin(HttpResponseMessage response, string? origin)
    {
        if (origin is null)
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        else
            Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }
}
