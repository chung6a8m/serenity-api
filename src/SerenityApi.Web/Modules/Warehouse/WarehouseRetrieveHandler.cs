namespace SerenityApi.Warehouse;

public sealed class WarehouseRetrieveHandler(IRequestContext context)
    : RetrieveRequestHandlerAsync<WarehouseRow, RetrieveRequest, RetrieveResponse<WarehouseRow>>(context);
