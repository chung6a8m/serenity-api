using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using SerenityApi.Authentication;
using System.Data;

namespace SerenityApi.Warehouse;

[Route("api/v1/Warehouse/[action]")]
[ApiExplorerSettings(GroupName = "warehouse-proof", IgnoreApi = false)]
[EnableCors(ProofAuthentication.WebProbeCorsPolicy)]
[DefaultConnection]
public sealed class WarehouseEndpoint : ServiceEndpoint
{
    internal const string ReadPolicy = "WarehouseRead";

    [HttpPost]
    [Authorize(Policy = ReadPolicy)]
    [IgnoreAntiforgeryToken]
    [WarehouseJsonRequest]
    public async Task<ActionResult<ListResponse<WarehouseRow>>> List(IDbConnection connection, ListRequest? request,
        [FromServices] WarehouseListHandler handler, CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType())
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);

        try
        {
            if (request is null)
                throw DataValidation.ArgumentNull(nameof(request), Localizer);

            return new Result<ListResponse<WarehouseRow>>(await handler.ListAsync(connection, request, cancellationToken));
        }
        catch (ValidationError error)
        {
            return ValidationFailure(error);
        }
    }

    [HttpPost]
    [Authorize(Policy = ReadPolicy)]
    [IgnoreAntiforgeryToken]
    [WarehouseJsonRequest]
    public async Task<ActionResult<RetrieveResponse<WarehouseRow>>> Retrieve(IDbConnection connection,
        RetrieveRequest? request, [FromServices] WarehouseRetrieveHandler handler, CancellationToken cancellationToken)
    {
        if (!Request.HasJsonContentType())
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);

        try
        {
            if (request is null)
                throw DataValidation.ArgumentNull(nameof(request), Localizer);

            return new Result<RetrieveResponse<WarehouseRow>>(await handler.RetrieveAsync(connection, request, cancellationToken));
        }
        catch (ValidationError error)
        {
            return ValidationFailure(error);
        }
    }

    private ResultWithStatus<ServiceResponse> ValidationFailure(ValidationError error)
    {
        var status = error.ErrorCode switch
        {
            "AccessDenied" => StatusCodes.Status403Forbidden,
            "EntityNotFound" => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };
        var result = error.ConvertToResponse<ServiceResponse>(HttpContext);
        if (result.Error is not null)
            result.Error.Details = null;
        return new ResultWithStatus<ServiceResponse>(status, result);
    }
}
