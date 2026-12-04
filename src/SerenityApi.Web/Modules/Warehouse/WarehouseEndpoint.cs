using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using SerenityApi.Authentication;
using SerenityApi.Initialization;
using System.Data;

namespace SerenityApi.Warehouse;

[Route("api/v1/Warehouse/[action]")]
[ApiExplorerSettings(GroupName = "warehouse-proof", IgnoreApi = false)]
[EnableCors(ProofAuthentication.WebProbeCorsPolicy)]
[DefaultConnection]
[Authorize(Policy = ReadPolicy)]
[IgnoreAntiforgeryToken]
[ServiceAuthorize(typeof(WarehouseRow))]
[ApiServiceErrors]
public sealed class WarehouseEndpoint : ServiceEndpoint
{
    internal const string ReadPolicy = "WarehouseRead";
    private const int QueryTimeoutSeconds = 5;

    [HttpPost]
    [WarehouseJsonRequest]
    public async Task<ActionResult<ListResponse<WarehouseRow>>> List(IDbConnection connection, WarehouseListRequest request,
        [FromServices] WarehouseListHandler handler, CancellationToken cancellationToken)
    {
        connection.SetCommandTimeout(QueryTimeoutSeconds);
        return new Result<ListResponse<WarehouseRow>>(await handler.ListAsync(connection, request.ToListRequest(), cancellationToken));
    }

    [HttpPost]
    [WarehouseJsonRequest]
    public async Task<ActionResult<RetrieveResponse<WarehouseRow>>> Retrieve(IDbConnection connection,
        WarehouseRetrieveRequest request, [FromServices] WarehouseRetrieveHandler handler, CancellationToken cancellationToken)
    {
        connection.SetCommandTimeout(QueryTimeoutSeconds);
        return new Result<RetrieveResponse<WarehouseRow>>(await handler.RetrieveAsync(connection, request.ToRetrieveRequest(), cancellationToken));
    }

    [HttpPost]
    [WarehouseJsonRequest]
    public async Task<ActionResult<WarehouseLookupResponse>> Lookup(IDbConnection connection,
        WarehouseLookupRequest request, [FromServices] WarehouseListHandler handler, CancellationToken cancellationToken)
    {
        connection.SetCommandTimeout(QueryTimeoutSeconds);
        var page = await handler.ListAsync(connection, request.ToListRequest(), cancellationToken);
        var items = page.Entities.Select(row => new WarehouseLookupItem(row.WarehouseId!.Value, row.Name!)).ToArray();
        return new Result<WarehouseLookupResponse>(new(items, page.Skip, page.Take, page.More == true));
    }
}
