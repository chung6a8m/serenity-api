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

    [HttpPost]
    [WarehouseJsonRequest]
    public async Task<ActionResult<ListResponse<WarehouseRow>>> List(IDbConnection connection, ListRequest request,
        [FromServices] WarehouseListHandler handler, CancellationToken cancellationToken) =>
        new Result<ListResponse<WarehouseRow>>(await handler.ListAsync(connection, request, cancellationToken));

    [HttpPost]
    [WarehouseJsonRequest]
    public async Task<ActionResult<RetrieveResponse<WarehouseRow>>> Retrieve(IDbConnection connection,
        RetrieveRequest request, [FromServices] WarehouseRetrieveHandler handler, CancellationToken cancellationToken) =>
        new Result<RetrieveResponse<WarehouseRow>>(await handler.RetrieveAsync(connection, request, cancellationToken));
}
