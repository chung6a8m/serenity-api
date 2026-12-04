namespace SerenityApi.Warehouse;

[DefaultConnection, TableName("Warehouses")]
[DisplayText("Warehouses"), InstanceName("Warehouse")]
[ReadPermission(WarehousePermissionKeys.Read)]
public sealed class WarehouseRow : Row<WarehouseRow.RowFields>, IIdRow, INameRow
{
    [DisplayText("Warehouse Id"), PrimaryKey, NotNull, IdProperty]
    public Guid? WarehouseId { get => fields.WarehouseId[this]; set => fields.WarehouseId[this] = value; }

    [DisplayText("Code"), Size(32), NotNull, QuickSearch]
    public string? Code { get => fields.Code[this]; set => fields.Code[this] = value; }

    [DisplayText("Name"), Size(256), NotNull, QuickSearch, NameProperty]
    public string? Name { get => fields.Name[this]; set => fields.Name[this] = value; }

    [DisplayText("Note"), Size(1000)]
    public string? Note { get => fields.Note[this]; set => fields.Note[this] = value; }

    public class RowFields : RowFieldsBase
    {
        public GuidField WarehouseId = null!;
        public StringField Code = null!;
        public StringField Name = null!;
        public StringField Note = null!;
    }
}
