namespace SerenityApi.Warehouse;

public sealed class WarehouseListHandler(IRequestContext context)
    : ListRequestHandlerAsync<WarehouseRow, ListRequest, ListResponse<WarehouseRow>>(context)
{
    protected override RequestHandlerSettings GetHandlerSettings() => base.GetHandlerSettings().With(settings =>
    {
        settings.DefaultPageSize = 50;
        settings.MaxPageSize = 200;
    });
}
