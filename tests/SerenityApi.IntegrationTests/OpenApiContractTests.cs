using Json.Schema;
using SerenityApi.Warehouse;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace SerenityApi.IntegrationTests;

[Collection("Serenity host")]
public sealed class OpenApiContractTests(AuthenticationFixture fixture) : IClassFixture<AuthenticationFixture>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task HostOpenApiDescribesOnlyThePublishedOperationsAndMatchesTheirWireResponses()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/openapi/api-v1.json", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var responseText = await response.Content.ReadAsStringAsync(Cancellation);
        var snapshot = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "api-v1.openapi.json"), Cancellation);
        Assert.Equal(snapshot, responseText);
        var openApi = JsonNode.Parse(responseText)!;
        var paths = openApi["paths"]!.AsObject();
        Assert.Equal(
            [
                "/api/v1/Warehouse/List", "/api/v1/Warehouse/Lookup", "/api/v1/Warehouse/Retrieve", "/api/v1/me",
                "/api/v1/sessions", "/api/v1/sessions/revoke", "/api/v1/sessions/revoke-all"
            ],
            paths.Select(path => path.Key).Order(StringComparer.Ordinal));

        var reader = await AuthenticationProofTests.CreateUser(fixture, "openapi-reader", allowRead: true);
        var token = await AuthenticationProofTests.GrantAccessToken(client, reader);
        const string listInput = """
            {"Take":1,"Sort":["Name desc"],"Criteria":[["Code"],"=","SAPI-DEMO"],
             "EqualityFilter":{"Code":"SAPI-DEMO","Note":null},"ExcludeColumns":["Note"]}
            """;
        var list = await CheckAsync("WarehouseList", "/api/v1/Warehouse/List", HttpMethod.Post, token, listInput);
        Assert.Equal("SAPI-DEMO", Assert.Single(list["Entities"]!.AsArray())!["Code"]!.GetValue<string>());
        var invalidCriteria = await CheckAsync("WarehouseList", "/api/v1/Warehouse/List", HttpMethod.Post, token,
            """{"Criteria":[["NotPublic"],"=","SAPI-DEMO"]}""", HttpStatusCode.BadRequest, requestMatchesSchema: false);
        Assert.NotNull(invalidCriteria["Error"]!["Code"]);
        var listSchema = paths["/api/v1/Warehouse/List"]!["post"]!["requestBody"]!["content"]!["application/json"]!["schema"]!;
        Assert.False(SchemaAllows(listSchema,
            JsonSerializer.SerializeToElement(new { Criteria = new object[] { new[] { "WarehouseId" }, "=", "SAPI-DEMO" } })));

        const string id = "00000000-0000-4000-8000-000000000001";
        var lookup = await CheckAsync("WarehouseLookup", "/api/v1/Warehouse/Lookup", HttpMethod.Post, token,
            """{"Search":"SAPI-DEMO","Take":1}""");
        var option = Assert.Single(lookup["Entities"]!.AsArray())!;
        Assert.Equal(id, option["WarehouseId"]!.GetValue<string>());
        Assert.NotNull(option["Name"]);
        Assert.Equal(1, lookup["Take"]!.GetValue<int>());
        Assert.False(lookup["More"]!.GetValue<bool>());
        var oversized = await CheckAsync("WarehouseLookup", "/api/v1/Warehouse/Lookup", HttpMethod.Post, token,
            "{}" + new string(' ', 16384), HttpStatusCode.RequestEntityTooLarge);
        Assert.Equal("RequestTooLarge", oversized["Error"]!["Code"]!.GetValue<string>());

        var retrieve = await CheckAsync("WarehouseRetrieve", "/api/v1/Warehouse/Retrieve", HttpMethod.Post, token,
            $$"""{"EntityId":"{{id}}","ExcludeColumns":["Note"]}""");
        Assert.Equal(id, retrieve["Entity"]!["WarehouseId"]!.GetValue<string>());

        var me = await CheckAsync("GetMe", "/api/v1/me", HttpMethod.Get, token);
        Assert.Equal(WarehousePermissionKeys.Read, Assert.Single(me["Permissions"]!.AsArray())!.GetValue<string>());

        var sessions = await CheckAsync("ListSessions", "/api/v1/sessions", HttpMethod.Get, token);
        Assert.True(Assert.Single(sessions["Entities"]!.AsArray())!["IsCurrent"]!.GetValue<bool>());

        var notFound = await CheckAsync("RevokeSession", "/api/v1/sessions/revoke", HttpMethod.Post, token,
            """{"SessionId":"00000000-0000-4000-8000-000000000002"}""", HttpStatusCode.NotFound);
        Assert.Equal("EntityNotFound", notFound["Error"]!["Code"]!.GetValue<string>());

        var rejected = await CheckAsync("GetMe", "/api/v1/me", HttpMethod.Get, null, status: HttpStatusCode.Unauthorized);
        Assert.Equal("NotLoggedIn", rejected["Error"]!["Code"]!.GetValue<string>());

        var revoked = await CheckAsync("RevokeAllSessions", "/api/v1/sessions/revoke-all", HttpMethod.Post, token, "{}");
        Assert.Empty(revoked.AsObject());

        async Task<JsonNode> CheckAsync(string operationId, string path, HttpMethod method, string? accessToken,
            string? requestBody = null, HttpStatusCode status = HttpStatusCode.OK, bool requestMatchesSchema = true)
        {
            var operation = Assert.Single(paths[path]!.AsObject());
            Assert.Equal(method.Method.ToLowerInvariant(), operation.Key);
            var metadata = operation.Value!;
            Assert.Equal(operationId, metadata["operationId"]!.GetValue<string>());
            Assert.NotNull(metadata["security"]!.AsArray().Single()!["Bearer"]);
            Assert.Null(metadata["parameters"]);

            using var request = new HttpRequestMessage(method, path);
            if (accessToken is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            if (requestBody is not null)
            {
                using var requestJson = JsonDocument.Parse(requestBody);
                Assert.Equal(requestMatchesSchema,
                    SchemaAllows(metadata["requestBody"]!["content"]!["application/json"]!["schema"]!, requestJson.RootElement));
                request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");
            }
            else
                Assert.Null(metadata["requestBody"]);

            using var observed = await client.SendAsync(request, Cancellation);
            Assert.Equal(status, observed.StatusCode);
            Assert.True(observed.Headers.CacheControl?.NoStore);
            Assert.Equal("application/json", observed.Content.Headers.ContentType?.MediaType);
            var expected = metadata["responses"]![((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture)]!;
            Assert.True(SchemaAllows(expected["headers"]!["Cache-Control"]!["schema"]!,
                JsonSerializer.SerializeToElement(observed.Headers.CacheControl!.ToString())),
                $"Schema rejected {operationId} Cache-Control: {observed.Headers.CacheControl}.");
            if (status == HttpStatusCode.Unauthorized)
            {
                Assert.NotNull(expected["headers"]!["WWW-Authenticate"]);
                Assert.Contains(observed.Headers.WwwAuthenticate, challenge => challenge.Scheme == "Bearer");
            }
            var payload = JsonNode.Parse(await observed.Content.ReadAsStringAsync(Cancellation))!;
            Assert.True(SchemaAllows(expected["content"]!["application/json"]!["schema"]!,
                JsonSerializer.SerializeToElement(payload)), $"Schema rejected {operationId} response with status {status}.");
            return payload;
        }

        bool SchemaAllows(JsonNode schema, JsonElement payload)
        {
            var root = schema.DeepClone().AsObject();
            root["$schema"] = "https://json-schema.org/draft/2020-12/schema";
            root["$defs"] = openApi["components"]!["schemas"]!.DeepClone();
            return JsonSchema.FromText(root.ToJsonString().Replace("#/components/schemas/", "#/$defs/",
                    StringComparison.Ordinal))
                .Evaluate(payload, new EvaluationOptions { RequireFormatValidation = true })
                .IsValid;
        }
    }
}
