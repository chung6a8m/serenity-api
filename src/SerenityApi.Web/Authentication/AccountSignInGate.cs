using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using SerenityApi.AppServices;
using System.Security.Claims;

namespace SerenityApi.Authentication;

public sealed class AccountSignInGate(
    IApiPrincipalAdapter principalAdapter,
    UserCredentials credentials,
    AuthDbContext database,
    IEnumerable<IPasswordSignInPolicy> signInPolicies,
    IEnumerable<IAccountSetupRequirement> setupRequirements)
{
    public async ValueTask<ClaimsPrincipal?> ResolveCookieAsync(ClaimsPrincipal? cookie, CancellationToken cancellationToken)
    {
        if (cookie?.Identity?.IsAuthenticated != true ||
            !BrowserLogin.TryRead(cookie, out var login) ||
            await ResolveAsync(cookie, cancellationToken) is not { } principal)
            return null;

        return await database.BrowserLoginSessions.AnyAsync(session => session.Id == login.Id &&
            session.RevokedAt == null, cancellationToken) ? principal : null;
    }

    public async ValueTask<ClaimsPrincipal?> ResolveAsync(ClaimsPrincipal authenticatedSubject,
        CancellationToken cancellationToken)
    {
        if (!AccountRevision.TryRead(authenticatedSubject, out var revision) ||
            !AccountRevision.TryReadSubject(authenticatedSubject.GetClaim(OpenIddictConstants.Claims.Subject), out var userId))
            return null;

        var user = await credentials.GetAccountAsync(userId, cancellationToken);
        if (user is not { IsActive: 1 } || user.SecurityRevision != revision || !UserCredentials.IsLocalSource(user.Source))
            return null;

        var principal = await principalAdapter.ResolveAsync(authenticatedSubject, cancellationToken);
        if (principal is null ||
            !string.Equals(principal.Identity?.Name, user.Username, StringComparison.Ordinal) ||
            signInPolicies.Any(policy => policy.GetDenial(user) is not null) ||
            setupRequirements.Any(requirement => requirement.IsRequired(principal)))
        {
            return null;
        }

        AccountRevision.Attach((ClaimsIdentity)principal.Identity!, revision);
        return principal;
    }
}
