using Microsoft.AspNetCore.Authorization;
using System.Data;

namespace SerenityApi.Warehouse;

[Route("api/v1/Warehouse/[action]")]
[DefaultConnection]
public sealed class WarehouseEndpoint : ServiceEndpoint
{
    internal const string ReadPolicy = "WarehouseRead";

    [HttpPost]
    [Authorize(Policy = ReadPolicy)]
    [IgnoreAntiforgeryToken]
    [JsonRequest(AllowForm = false, AllowQuery = false)]
    public async Task<ActionResult<ListResponse<WarehouseRow>>> List(IDbConnection connection, ListRequest? request,
        [FromServices] WarehouseListHandler handler, CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType())
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);

        if (request is null)
            throw DataValidation.ArgumentNull(nameof(request), Localizer);

        try
        {
            return new Result<ListResponse<WarehouseRow>>(await handler.ListAsync(connection, request, cancellationToken));
        }
        catch (ValidationError error) when (error.ErrorCode == "AccessDenied")
        {
            return new ResultWithStatus<ServiceResponse>(StatusCodes.Status403Forbidden,
                error.ConvertToResponse<ServiceResponse>(HttpContext));
        }
    }
}
