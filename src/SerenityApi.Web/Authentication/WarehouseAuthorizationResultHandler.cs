using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using OpenIddict.Validation.AspNetCore;

namespace SerenityApi.Authentication;

internal sealed class WarehouseAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler defaultHandler = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult result)
    {
        if (!policy.AuthenticationSchemes.Contains(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme))
        {
            await defaultHandler.HandleAsync(next, context, policy, result);
            return;
        }

        context.Response.Headers.CacheControl = "no-store";
        await defaultHandler.HandleAsync(next, context, policy, result);
        if (result.Succeeded || context.Response.HasStarted)
            return;

        var error = result.Challenged
            ? new ServiceError { Code = "NotLoggedIn", Message = "A valid bearer token is required." }
            : new ServiceError { Code = "AccessDenied", Message = "The bearer token does not grant access." };
        await context.Response.WriteAsJsonAsync(new ServiceResponse { Error = error },
            JSON.Defaults.Strict, context.RequestAborted);
    }
}
