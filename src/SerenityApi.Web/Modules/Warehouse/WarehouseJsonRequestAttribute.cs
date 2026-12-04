using Microsoft.AspNetCore.Mvc.Filters;
using System.Text.Json;

namespace SerenityApi.Warehouse;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class WarehouseJsonRequestAttribute : JsonRequestAttribute
{
    public WarehouseJsonRequestAttribute()
    {
        AllowForm = false;
        AllowQuery = false;
    }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var parsed = false;
        try
        {
            await base.OnActionExecutionAsync(context, () =>
            {
                parsed = true;
                return next();
            });
        }
        catch (JsonException) when (!parsed)
        {
            context.Result = new ResultWithStatus<ServiceResponse>(StatusCodes.Status400BadRequest,
                new ServiceResponse
                {
                    Error = new ServiceError { Code = "InvalidRequest", Message = "The request body is not valid for this operation." }
                });
        }
    }
}
