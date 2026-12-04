using System.Net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;
using static SerenityApi.IntegrationTests.AuthenticationProofTests;

namespace SerenityApi.IntegrationTests;

public sealed partial class RefreshLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpiredFamilyRequiresFreshBrowserLoginEvenWithAValidCookie(bool absolute)
    {
        fixture.Clock.Reset();
        var user = await CreateUser(fixture, absolute ? "absolute-browser" : "idle-browser", allowRead: true);
        await using var host = fixture.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme,
                options => options.ExpireTimeSpan = TimeSpan.FromDays(10))));
        using var browser = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        using var tokenClient = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = browser.BaseAddress!,
            HandleCookies = false
        });

        var initial = NewBrowserRequest();
        var initialCode = await GrantCode(browser, user, initial);
        using var original = await ExchangeCode(tokenClient, initialCode, initial.Verifier, ClientId, Callback);
        var tokens = await ReadTokenPair(original);
        var originalFamily = await ReadFamily(user);

        if (absolute)
        {
            for (var day = 6; day <= 24; day += 6)
            {
                fixture.Clock.Advance(TimeSpan.FromDays(6));
                tokens = await Rotate(tokenClient, tokens.RefreshToken);
                using var renewed = await browser.GetAsync("/Account/ChangePassword", Cancellation);
                Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
                Assert.True(renewed.Headers.Contains("Set-Cookie"));
            }
        }

        fixture.Clock.Advance(TimeSpan.FromDays(absolute ? 6 : 7) - TimeSpan.FromSeconds(1));
        var inFlight = NewBrowserRequest();
        using var consentPage = await browser.GetAsync(inFlight.Path, Cancellation);
        var consentForm = await ReadForm(consentPage);
        using var consent = await SubmitConsent(browser, consentForm, consentForm["__RequestVerificationToken"]);
        var beforeDeadlineCode = ReadAuthorizationCode(consent, inFlight);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));

        using var stillSignedIn = await browser.GetAsync("/Account/ChangePassword", Cancellation);
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);

        var withoutPrompt = NewBrowserRequest();
        await GetLoginUrl(browser, withoutPrompt);

        using var staleConsent = await SubmitConsent(browser, consentForm, consentForm["__RequestVerificationToken"]);
        AssertLoginRequired(staleConsent, inFlight);
        using var silent = await browser.GetAsync(QueryHelpers.AddQueryString(withoutPrompt.Path, "prompt", "none"),
            Cancellation);
        AssertLoginRequired(silent, withoutPrompt);

        using var oldCode = await ExchangeCode(tokenClient, beforeDeadlineCode, inFlight.Verifier, ClientId, Callback);
        await AssertGrantError(oldCode);
        Assert.Equal(originalFamily.Id, (await ReadFamily(user)).Id);

        var freshCode = await GrantCode(browser, user, withoutPrompt);
        using var fresh = await ExchangeCode(tokenClient, freshCode, withoutPrompt.Verifier, ClientId, Callback);
        var reauthenticated = await ReadTokenPair(fresh);
        await AssertApiStatus(tokenClient, reauthenticated.AccessToken, HttpStatusCode.OK);
    }

    private static AuthorizationRequest NewBrowserRequest() => AuthorizationRequest.Create(
        clientId: ClientId, redirectUri: Callback, scope: "warehouse.read offline_access");

    private static void AssertLoginRequired(HttpResponseMessage response, AuthorizationRequest request)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var callback = Assert.IsType<Uri>(response.Headers.Location);
        Assert.Equal(request.RedirectUri, callback.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(callback.Query);
        Assert.True(string.Equals(request.State, query["state"], StringComparison.Ordinal),
            "The login_required callback did not preserve state.");
        Assert.Equal("login_required", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
    }
}
