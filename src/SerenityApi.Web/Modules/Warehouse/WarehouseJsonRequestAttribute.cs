using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;
using System.Text.Json;

namespace SerenityApi.Warehouse;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class WarehouseJsonRequestAttribute : JsonRequestAttribute
{
    public WarehouseJsonRequestAttribute()
    {
        AllowForm = false;
        AllowQuery = false;
        AllowGet = false;
    }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!MediaTypeHeaderValue.TryParse(context.HttpContext.Request.ContentType, out var mediaType) ||
            !mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
            (mediaType.Charset.HasValue && !HeaderUtilities.RemoveQuotes(mediaType.Charset).Equals("utf-8",
                StringComparison.OrdinalIgnoreCase)) || context.HttpContext.Request.Headers.ContainsKey(HeaderNames.ContentEncoding))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status415UnsupportedMediaType);
            return;
        }

        var invoked = false;
        try
        {
            await base.OnActionExecutionAsync(context, () =>
            {
                if (!context.ActionArguments.TryGetValue(ParamName, out var request) || request is null)
                {
                    RejectBody();
                    return Task.FromResult(new ActionExecutedContext(context, context.Filters, context.Controller)
                    {
                        Canceled = true,
                        Result = context.Result
                    });
                }

                invoked = true;
                return next();
            });
        }
        catch (JsonException) when (!invoked)
        {
            RejectBody();
        }

        void RejectBody() =>
            context.Result = new ResultWithStatus<ServiceResponse>(StatusCodes.Status400BadRequest,
                new ServiceResponse
                {
                    Error = new ServiceError { Code = "InvalidRequest", Message = "The request body is not valid for this operation." }
                });
    }
}
