namespace SerenityApi.Warehouse;

public sealed class WarehouseListHandler(IRequestContext context)
    : ListRequestHandlerAsync<WarehouseRow, ListRequest, ListResponse<WarehouseRow>>(context)
{
    protected override RequestHandlerSettings GetHandlerSettings() => base.GetHandlerSettings().With(settings =>
    {
        settings.DefaultPageSize = 50;
        settings.MaxPageSize = 200;
    });

    protected override async Task ApplyFiltersAsync(SqlQuery query, CancellationToken cancellationToken = default)
    {
        await base.ApplyFiltersAsync(query, cancellationToken);
        WarehouseReadScope.Apply(query, User);
    }

    protected override bool AllowSelectField(Field field) =>
        WarehouseRequestFields.IsPublic(field.PublicName) && base.AllowSelectField(field);
}
