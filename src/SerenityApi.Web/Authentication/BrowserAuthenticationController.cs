using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using OpenIddict.Abstractions;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace SerenityApi.Authentication;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class BrowserAuthenticationController(
    IUserPasswordValidator passwordValidator,
    IUserRetrieveService users,
    IEnumerable<IPasswordSignInPolicy> signInPolicies,
    IApiPrincipalAdapter principalAdapter,
    IAntiforgery antiforgery) : Controller
{
    private const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;

    [HttpGet("/Account/Login")]
    public IActionResult Login([FromQuery] string? returnUrl)
    {
        if (returnUrl is not null && !Url.IsLocalUrl(returnUrl))
            return BadRequest();

        return LoginPage(returnUrl);
    }

    [HttpPost("/Account/Login")]
    public async Task<IActionResult> Login(
        [FromForm] string? username, [FromForm] string? password, [FromForm] string? returnUrl,
        CancellationToken cancellationToken)
    {
        if (returnUrl is not null && !Url.IsLocalUrl(returnUrl))
            return BadRequest();

        // Remember the membership ID before password verification so reuse of a
        // username between validation and sign-in cannot switch the account.
        var candidate = string.IsNullOrWhiteSpace(username) ? null : users.ByUsername(username.Trim());
        if (candidate is not UserDefinition user ||
            passwordValidator.Validate(ref username, password) != PasswordValidationResult.Valid ||
            signInPolicies.Any(policy => policy.GetDenial(user) is not null))
        {
            return LoginPage(returnUrl, invalidCredentials: true);
        }

        var subject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(OpenIddictConstants.Claims.Subject, user.Id)], CookieScheme));
        var principal = await principalAdapter.ResolveAsync(subject, cancellationToken);
        if (principal is null || !string.Equals(principal.Identity?.Name, username, StringComparison.Ordinal))
            return LoginPage(returnUrl, invalidCredentials: true);

        var cookiePrincipal = new ClaimsPrincipal(new ClaimsIdentity(principal.Claims, CookieScheme));
        await HttpContext.SignInAsync(CookieScheme, cookiePrincipal);

        if (returnUrl is not null)
            return LocalRedirect(returnUrl);

        return AuthenticationHtml.Page(Response, "Signed in", "<p>Your account is signed in.</p>");
    }

    private ContentResult LoginPage(string? returnUrl, bool invalidCredentials = false)
    {
        var formAction = HtmlEncoder.Default.Encode(Request.PathBase.Add(Request.Path).ToUriComponent());
        var encodedReturnUrl = HtmlEncoder.Default.Encode(returnUrl ?? "");
        var token = AuthenticationHtml.AntiforgeryInput(antiforgery, HttpContext);
        var error = invalidCredentials ? """<p role="alert">Sign-in failed.</p>""" : "";
        return AuthenticationHtml.Page(Response, "Sign in", $"""
            {error}
            <form action="{formAction}" method="post">
              {token}
              <input type="hidden" name="ReturnUrl" value="{encodedReturnUrl}">
              <p><label>Username <input name="Username" autocomplete="username" required></label></p>
              <p><label>Password <input type="password" name="Password" autocomplete="current-password" required></label></p>
              <button type="submit">Sign in</button>
            </form>
            """, invalidCredentials ? StatusCodes.Status401Unauthorized : StatusCodes.Status200OK);
    }
}
