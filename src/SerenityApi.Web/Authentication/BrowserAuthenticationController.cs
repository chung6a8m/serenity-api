using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using OpenIddict.Abstractions;
using SerenityApi.AppServices;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace SerenityApi.Authentication;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class BrowserAuthenticationController(
    UserPasswordValidator passwordValidator,
    AccountSignInGate signInGate,
    LoginSourceThrottle sourceThrottle,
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

        if (!sourceThrottle.Attempt(HttpContext.Connection.RemoteIpAddress) ||
            passwordValidator.Validate(ref username, password, out var user) != PasswordValidationResult.Valid ||
            user is null)
        {
            return LoginPage(returnUrl, invalidCredentials: true);
        }

        var subject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(OpenIddictConstants.Claims.Subject, user.Id)], CookieScheme));
        var principal = await signInGate.ResolveAsync(subject, cancellationToken);
        if (principal is null || !string.Equals(principal.Identity?.Name, username, StringComparison.Ordinal))
            return LoginPage(returnUrl, invalidCredentials: true);

        var cookieIdentity = new ClaimsIdentity(principal.Claims, CookieScheme);
        cookieIdentity.AddClaim(new Claim(BrowserLogin.ClaimType, Guid.NewGuid().ToString("D")));
        await HttpContext.SignInAsync(CookieScheme, new ClaimsPrincipal(cookieIdentity));

        if (returnUrl is not null)
            return LocalRedirect(returnUrl);

        var changePasswordUrl = HtmlEncoder.Default.Encode(Request.PathBase.Add("/Account/ChangePassword").ToUriComponent());
        return AuthenticationHtml.Page(Response, "Signed in", $"""
            <p>Your account is signed in.</p>
            <p><a href="{changePasswordUrl}">Change password</a></p>
            """);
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
