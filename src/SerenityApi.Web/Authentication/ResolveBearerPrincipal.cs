using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using System.Security.Claims;

namespace SerenityApi.Authentication;

internal sealed class ResolveBearerPrincipal(IApiPrincipalAdapter adapter, AccountSecurityStore accountSecurity,
    IHttpContextAccessor httpContext, AuthDbContext database, TimeProvider clock)
    : IOpenIddictValidationHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>
{
    public async ValueTask HandleAsync(OpenIddictValidationEvents.ProcessAuthenticationContext context)
    {
        if (context.AccessTokenPrincipal is not { } validated)
            return;

        var cancellationToken = httpContext.HttpContext?.RequestAborted ?? default;
        var now = clock.GetUtcNow();
        if (validated.GetExpirationDate() is not { } expiration || expiration <= now ||
            !AccountRevision.TryRead(validated, out var revision) ||
            !AccountRevision.TryReadSubject(validated.GetClaim(Claims.Subject), out var userId) ||
            await accountSecurity.GetActiveRevisionAsync(userId, cancellationToken) != revision ||
            !await TokenFamily.BoundTo(database.TokenFamilies, validated, validated.GetClaim(Claims.ClientId))
                .AnyAsync(family => family.RevokedAt == null && family.AbsoluteExpiresAt > now &&
                    family.IdleExpiresAt > now, cancellationToken))
        {
            context.Reject(error: Errors.InvalidToken);
            return;
        }

        var resolved = await adapter.ResolveAsync(validated, cancellationToken);
        if (resolved is null)
        {
            context.Reject(error: Errors.InvalidToken);
            return;
        }

        var identity = (ClaimsIdentity)resolved.Identity!;
        AccountRevision.Attach(identity, revision);
        identity.SetClaim(TokenFamily.IdClaim, validated.GetClaim(TokenFamily.IdClaim));
        context.AccessTokenPrincipal = resolved;
    }
}
