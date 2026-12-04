namespace SerenityApi.Warehouse;

public sealed class WarehouseLookupRequest
{
    private const int MaxSearchLength = 100;

    public string? Search { get; init; }
    public int? Skip { get; init; }
    public int? Take { get; init; }

    internal ListRequest ToListRequest()
    {
        if (Skip is < 0 || Take is < 0 || Search is not null &&
            !WarehouseRequestFields.IsWithinTextLimit(Search, MaxSearchLength))
            throw WarehouseRequestFields.InvalidRequest();

        return new ListRequest
        {
            ContainsText = Search?.Trim(),
            Skip = Skip ?? 0,
            Take = Take ?? 0,
            Sort = [new(nameof(WarehouseRow.Name), false), new(nameof(WarehouseRow.WarehouseId), false)],
            ColumnSelection = ColumnSelection.IdOnly,
            IncludeColumns = [nameof(WarehouseRow.Name)],
            IncludeMore = true,
            ExcludeTotalCount = true
        };
    }
}

public sealed record WarehouseLookupItem(Guid WarehouseId, string Name);

public sealed record WarehouseLookupResponse(WarehouseLookupItem[] Entities, int Skip, int Take, bool More);
