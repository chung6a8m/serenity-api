using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

internal sealed class ResolveBearerPrincipal(IApiPrincipalAdapter adapter, IHttpContextAccessor httpContext)
    : IOpenIddictValidationHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>
{
    public async ValueTask HandleAsync(OpenIddictValidationEvents.ProcessAuthenticationContext context)
    {
        if (context.AccessTokenPrincipal is not { } validated)
            return;

        var resolved = await adapter.ResolveAsync(validated, httpContext.HttpContext?.RequestAborted ?? default);
        if (resolved is null)
        {
            context.Reject(error: Errors.InvalidToken);
            return;
        }

        context.AccessTokenPrincipal = resolved;
    }
}
