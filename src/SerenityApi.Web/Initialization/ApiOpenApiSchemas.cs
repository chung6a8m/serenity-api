using System.Text.Json.Nodes;

namespace SerenityApi.Initialization;

internal static class ApiOpenApiSchemas
{
    public static JsonObject Create()
    {
        var listInput = Object(
            ("Skip", Describe(Nullable(Int32(minimum: 0)), "null has the same meaning as zero.")),
            ("Take", Describe(Nullable(Int32(minimum: 0)), "The server uses 50 when absent, null or zero and caps positive values at 200.")),
            ("ExcludeTotalCount", Nullable(Boolean())),
            ("IncludeMore", Nullable(Boolean())),
            ("Sort", Nullable(ArrayOf(new JsonObject
            {
                ["type"] = "string",
                ["pattern"] = "^(WarehouseId|Code|Name|Note)( desc)?$",
                ["examples"] = new JsonArray("Name", "Name desc")
            }))),
            ("Criteria", Nullable(Criteria())),
            ("EqualityFilter", Describe(new JsonObject
            {
                ["anyOf"] = new JsonArray(Ref("WarehouseEqualityFilter"), new JsonObject { ["type"] = "null" })
            }, "Filter by public field values. A null value is ignored.")),
            ("ExcludeColumns", Nullable(ArrayOf(WarehouseColumn()))),
            ("IncludeColumns", Nullable(ArrayOf(WarehouseColumn()))),
            ("ContainsText", Nullable(Text())));
        var retrieveInput = Require(Object(
            ("EntityId", Text("uuid")),
            ("ExcludeColumns", Nullable(ArrayOf(WarehouseColumn()))),
            ("IncludeColumns", Nullable(ArrayOf(WarehouseColumn())))), "EntityId");

        return new JsonObject
        {
            ["ListInput"] = listInput,
            ["RetrieveInput"] = retrieveInput,
            ["WarehouseEqualityFilter"] = Object(
                ("WarehouseId", Nullable(Text("uuid"))),
                ("Code", Nullable(Text())),
                ("Name", Nullable(Text())),
                ("Note", Nullable(Text()))),
            ["WarehouseRow"] = Object(
                ("WarehouseId", Text("uuid")),
                ("Code", Text(maxLength: 32)),
                ("Name", Text(maxLength: 256)),
                ("Note", Describe(Text(maxLength: 1000), "Omitted when null or excluded from selection."))),
            ["WarehousePage"] = Require(Object(
                ("Entities", ArrayOf(Ref("WarehouseRow"))),
                ("TotalCount", Int32(minimum: 0)),
                ("Skip", Int32(minimum: 0)),
                ("Take", Int32(minimum: 0)),
                ("More", Boolean())), "Entities", "TotalCount", "Skip", "Take"),
            ["WarehouseDetail"] = Require(Object(("Entity", Ref("WarehouseRow"))), "Entity"),
            ["MeResponse"] = Require(Object(
                ("Subject", Describe(Text(), "Stable account subject.")),
                ("DisplayName", Text()),
                ("Permissions", ArrayOf(Text()))), "Subject", "DisplayName", "Permissions"),
            ["SessionInfo"] = Require(Object(
                ("SessionId", Describe(Text("uuid"), "Opaque session ID visible to its owner.")),
                ("IsCurrent", Boolean()),
                ("CreatedAt", Text("date-time")),
                ("LastSeenAt", Text("date-time")),
                ("AbsoluteExpiresAt", Text("date-time")),
                ("ClientId", Text())), "SessionId", "IsCurrent", "CreatedAt", "LastSeenAt", "AbsoluteExpiresAt", "ClientId"),
            ["SessionList"] = Require(Object(("Entities", ArrayOf(Ref("SessionInfo")))), "Entities"),
            ["RevokeSessionInput"] = Require(Object(("SessionId", new JsonObject
            {
                ["type"] = "string",
                ["format"] = "uuid",
                ["not"] = new JsonObject { ["const"] = "00000000-0000-0000-0000-000000000000" }
            })), "SessionId"),
            ["RevokeAllSessionsInput"] = Object(),
            ["EmptyResponse"] = Object(),
            ["ServiceFailure"] = Require(Object(("Error", Ref("ServiceError"))), "Error"),
            ["ServiceError"] = Require(Object(
                ("Code", Text()),
                ("Message", Text()),
                ("Arguments", Text()),
                ("ErrorId", Text())), "Code", "Message")
        };
    }

    public static JsonObject Ref(string schema) => new() { ["$ref"] = "#/components/schemas/" + schema };

    private static JsonObject Criteria() => Describe(new JsonObject
    {
        ["type"] = "array",
        ["minItems"] = 3,
        ["maxItems"] = 3,
        ["items"] = new JsonObject(),
        ["prefixItems"] = new JsonArray(
            new JsonObject
            {
                ["type"] = "array",
                ["minItems"] = 1,
                ["maxItems"] = 1,
                ["items"] = WarehouseColumn()
            },
            new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("=", "!=", ">", ">=", "<", "<=") },
            Text()),
        ["if"] = new JsonObject
        {
            ["type"] = "array",
            ["prefixItems"] = new JsonArray(ArrayOf(new JsonObject { ["const"] = "WarehouseId" }))
        },
        ["then"] = new JsonObject
        {
            ["prefixItems"] = new JsonArray(new JsonObject(), new JsonObject(), Text("uuid"))
        },
        ["examples"] = new JsonArray(new JsonArray(new JsonArray("Code"), "=", "SAPI-DEMO"))
    }, "Native Serenity comparison criteria for a single public field. WarehouseId requires a UUID value.");

    private static JsonObject WarehouseColumn() => new()
    {
        ["type"] = "string",
        ["enum"] = new JsonArray("WarehouseId", "Code", "Name", "Note")
    };

    private static JsonObject Object(params (string Name, JsonObject Schema)[] properties)
    {
        var fields = new JsonObject();
        foreach (var (name, schema) in properties)
            fields.Add(name, schema);
        return new JsonObject { ["type"] = "object", ["properties"] = fields, ["additionalProperties"] = false };
    }

    private static JsonObject Require(JsonObject schema, params string[] required)
    {
        schema["required"] = new JsonArray(required.Select(value => (JsonNode?)value).ToArray());
        return schema;
    }

    private static JsonObject Int32(int minimum) => new()
    {
        ["type"] = "integer", ["format"] = "int32", ["minimum"] = minimum, ["maximum"] = int.MaxValue
    };

    private static JsonObject Text(string? format = null, int? maxLength = null)
    {
        var schema = new JsonObject { ["type"] = "string" };
        if (format is not null)
            schema["format"] = format;
        if (maxLength is not null)
            schema["maxLength"] = maxLength;
        return schema;
    }

    private static JsonObject ArrayOf(JsonObject item) => new() { ["type"] = "array", ["items"] = item };

    private static JsonObject Boolean() => new() { ["type"] = "boolean" };

    private static JsonObject Nullable(JsonObject schema)
    {
        schema["type"] = new JsonArray(schema["type"]!.GetValue<string>(), "null");
        return schema;
    }

    private static JsonObject Describe(JsonObject schema, string description)
    {
        schema["description"] = description;
        return schema;
    }
}
