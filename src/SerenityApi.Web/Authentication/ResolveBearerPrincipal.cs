using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;

namespace SerenityApi.Authentication;

internal sealed class ResolveBearerPrincipal(IApiPrincipalAdapter adapter, IHttpContextAccessor httpContext,
    AuthDbContext database, TimeProvider clock)
    : IOpenIddictValidationHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>
{
    public async ValueTask HandleAsync(OpenIddictValidationEvents.ProcessAuthenticationContext context)
    {
        if (context.AccessTokenPrincipal is not { } validated)
            return;

        var cancellationToken = httpContext.HttpContext?.RequestAborted ?? default;
        var now = clock.GetUtcNow();
        if (validated.GetExpirationDate() is not { } expiration || expiration <= now ||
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

        context.AccessTokenPrincipal = resolved;
    }
}
