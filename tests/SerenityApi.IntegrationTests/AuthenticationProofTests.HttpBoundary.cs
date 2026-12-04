using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Text;
using Xunit;

namespace SerenityApi.IntegrationTests;

public sealed partial class AuthenticationProofTests
{
    [Fact]
    public async Task WarehouseEnforcesMethodAndJsonBodyAtTheHttpBoundary()
    {
        var user = await CreateUser("http-body", allowRead: true);
        using var browser = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);
        using var api = fixture.CreateClient();

        using var wrongMethod = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Get, WarehouseList);
        await AssertBoundaryError(wrongMethod, HttpStatusCode.MethodNotAllowed, "MethodNotAllowed");
        Assert.Contains("POST", wrongMethod.Content.Headers.Allow);

        using var form = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Post, WarehouseList,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["request"] = "{}" }));
        await AssertBoundaryError(form, HttpStatusCode.UnsupportedMediaType, "UnsupportedMediaType");

        using var encoded = new StringContent("{}", Encoding.UTF8, "application/json");
        encoded.Headers.ContentEncoding.Add("gzip");
        using var unsupportedCoding = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Post, WarehouseList, encoded);
        await AssertBoundaryError(unsupportedCoding, HttpStatusCode.UnsupportedMediaType, "UnsupportedMediaType");

        using var unsupportedCharset = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Post, WarehouseList,
            new StringContent("{}", Encoding.Unicode, "application/json"));
        await AssertBoundaryError(unsupportedCharset, HttpStatusCode.UnsupportedMediaType, "UnsupportedMediaType");

        using var empty = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Post, WarehouseList + "?request=%7B%7D",
            new StringContent("", Encoding.UTF8, "application/json"));
        await AssertBoundaryError(empty, HttpStatusCode.BadRequest, "InvalidRequest");

        using var nullBody = await SendWarehouseBoundaryRequest(api, token, HttpMethod.Post, WarehouseList,
            new StringContent("null", Encoding.UTF8, "application/json"));
        await AssertBoundaryError(nullBody, HttpStatusCode.BadRequest, "InvalidRequest");
    }

    [Theory]
    [InlineData(409, "Conflict")]
    [InlineData(429, "TooManyRequests")]
    [InlineData(500, "InternalError")]
    public async Task WarehouseErrorAdapterPreservesStatusAndSanitizesUnexpectedErrors(int status, string code)
    {
        var user = await CreateUser("http-fault", allowRead: true);
        using var browser = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);
        await using var host = fixture.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<MvcOptions>(options => options.Filters.Add(new BoundaryFaultFilter(status)))));
        using var api = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        using var response = await List(api, token);
        await AssertBoundaryError(response, (HttpStatusCode)status, code);
        if (status == 429)
            Assert.Equal(TimeSpan.FromSeconds(30), response.Headers.RetryAfter?.Delta);
        if (status == 500)
        {
            using var body = await ReadJson(response);
            var error = body.RootElement.GetProperty("Error");
            Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("ErrorId").GetString()));
            Assert.Equal("An unexpected error occurred.", error.GetProperty("Message").GetString());
        }
    }

    [Fact]
    public async Task WarehouseSqlFailureReturnsSafeInternalErrorAfterAuthentication()
    {
        var user = await CreateUser("http-warehouse-outage", allowRead: true);
        using var browser = fixture.CreateClient();
        var token = await GrantAccessToken(browser, user);
        using var api = fixture.CreateClient();
        using var initial = await List(api, token);
        await AssertWarehouseResult(initial, user);

        await RenameSqlObjectAsync("dbo.Warehouses", "UnavailableWarehouse");
        try
        {
            using var unavailable = await List(api, token);
            await AssertBoundaryError(unavailable, HttpStatusCode.InternalServerError, "InternalError");
            Assert.Empty(unavailable.Headers.WwwAuthenticate);
            Assert.Equal(user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Assert.Single(unavailable.Headers.GetValues("X-Test-User-Id")));
        }
        finally
        {
            await RenameSqlObjectAsync("dbo.UnavailableWarehouse", "Warehouses");
        }

        using var restored = await List(api, token);
        await AssertWarehouseResult(restored, user);
    }

    private static async Task<HttpResponseMessage> SendWarehouseBoundaryRequest(HttpClient client, string token,
        HttpMethod method, string path, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, Cancellation);
    }

    private static async Task AssertBoundaryError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var body = await ReadJson(response);
        var error = body.RootElement.GetProperty("Error");
        Assert.Equal(code, error.GetProperty("Code").GetString());
        Assert.False(error.TryGetProperty("Details", out _));
    }

    private sealed class BoundaryFaultFilter(int status) : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context)
        {
            if (status == 500)
                throw new InvalidOperationException("Synthetic exception details must stay private.");

            if (status == 429)
                context.HttpContext.Response.Headers.RetryAfter = "30";

            context.Result = new StatusCodeResult(status);
        }

        public void OnActionExecuted(ActionExecutedContext context) { }
    }
}
