using Microsoft.AspNetCore.Authentication.Cookies;
using OpenIddict.Abstractions;
using SerenityApi.AppServices;
using System.Globalization;
using System.Security.Claims;

namespace SerenityApi.Authentication;

public sealed class AccountSignInGate(
    IApiPrincipalAdapter principalAdapter,
    UserCredentials credentials,
    IEnumerable<IPasswordSignInPolicy> signInPolicies,
    IEnumerable<IAccountSetupRequirement> setupRequirements)
{
    public ValueTask<ClaimsPrincipal?> ResolveCookieAsync(ClaimsPrincipal? cookie, CancellationToken cancellationToken)
    {
        if (cookie?.Identity?.IsAuthenticated != true || cookie.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId)
            return ValueTask.FromResult<ClaimsPrincipal?>(null);

        var subject = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(OpenIddictConstants.Claims.Subject, userId)], CookieAuthenticationDefaults.AuthenticationScheme));
        return ResolveAsync(subject, cancellationToken);
    }

    public async ValueTask<ClaimsPrincipal?> ResolveAsync(ClaimsPrincipal authenticatedSubject,
        CancellationToken cancellationToken)
    {
        var principal = await principalAdapter.ResolveAsync(authenticatedSubject, cancellationToken);
        if (principal is null ||
            !int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
                CultureInfo.InvariantCulture, out var userId))
            return null;

        var user = await credentials.GetAccountAsync(userId, cancellationToken);
        if (user is not { IsActive: 1 } || !UserCredentials.IsLocalSource(user.Source) ||
            !string.Equals(principal.Identity?.Name, user.Username, StringComparison.Ordinal) ||
            signInPolicies.Any(policy => policy.GetDenial(user) is not null) ||
            setupRequirements.Any(requirement => requirement.IsRequired(principal)))
        {
            return null;
        }

        return principal;
    }
}
