using System.Buffers.Text;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Duende.IdentityModel.Client;

const string clientId = "sapi-dotnet-probe";
const string callbackOrigin = "http://127.0.0.1:4174";
const string redirectUri = callbackOrigin + "/callback";
const string warehouseId = "00000000-0000-4000-8000-000000000001";

if (args.Length is < 1 or > 2 || args[0] is not ("reader" or "denied") ||
    (args.Length == 2 && args[1] != "--refresh") ||
    !Uri.TryCreate(Environment.GetEnvironmentVariable("SAPI_PROBE_AUTHORITY"), UriKind.Absolute, out var authority) ||
    authority.Scheme != Uri.UriSchemeHttps || authority.AbsolutePath != "/" || !string.IsNullOrEmpty(authority.UserInfo) ||
    !string.IsNullOrEmpty(authority.Query) || !string.IsNullOrEmpty(authority.Fragment))
{
    Console.Error.WriteLine("Use reader or denied mode, optionally with --refresh, and set SAPI_PROBE_AUTHORITY to an HTTPS origin.");
    return 2;
}

var stage = "start loopback callback";
try
{
    using var callbackTimeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
    var state = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
    var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
    var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    var code = await GetCode(state, challenge, callbackTimeout.Token);

    using var http = new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
        BaseAddress = authority,
        Timeout = TimeSpan.FromSeconds(10)
    };
    stage = "token exchange";
    var tokenEndpoint = new Uri(authority, "/connect/token").AbsoluteUri;
    var session = new TokenSession(http, clientId, tokenEndpoint,
        await http.RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
    {
        Address = tokenEndpoint,
        ClientId = clientId,
        ClientCredentialStyle = ClientCredentialStyle.PostBody,
        Code = code,
        CodeVerifier = verifier,
        RedirectUri = redirectUri
    }));

    var isReader = args[0] == "reader";
    var forceRefresh = args.Length == 2;
    stage = forceRefresh ? "refresh" : "resolve access";
    var access = await Task.WhenAll(session.AccessAsync(forceRefresh), session.AccessAsync(forceRefresh));
    Require(string.Equals(access[0], access[1], StringComparison.Ordinal));
    var prefix = forceRefresh ? "Refresh succeeded. " : "";
    var expectedStatus = isReader ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
    stage = "List contract";
    using var list = await PostWarehouse(http, "List",
        new { Skip = 0, Take = 1, ExcludeTotalCount = false }, access[0], expectedStatus);
    stage = "Retrieve contract";
    using var detail = await PostWarehouse(http, "Retrieve", new { EntityId = warehouseId },
        access[1], expectedStatus);
    if (isReader)
    {
        stage = "read contract";
        var listed = list.RootElement;
        var entities = listed.GetProperty("Entities");
        Require(listed.GetProperty("Skip").GetInt32() == 0 && listed.GetProperty("Take").GetInt32() == 1 &&
            listed.GetProperty("TotalCount").GetInt32() == 1 && entities.GetArrayLength() == 1 &&
            IsFixture(entities[0]));
        var entity = detail.RootElement.GetProperty("Entity");
        Require(IsFixture(entity) && entity.GetProperty("Note").GetString() == "Synthetic note");
        stage = "field selection contract";
        using var selected = await PostWarehouse(http, "Retrieve",
            new { EntityId = warehouseId, ExcludeColumns = new[] { "Note" } }, await session.AccessAsync(), expectedStatus);
        entity = selected.RootElement.GetProperty("Entity");
        Require(IsFixture(entity) && !entity.TryGetProperty("Note", out _));
        Console.WriteLine(prefix + "List 200, Retrieve 200, synthetic fixture and field selection match");
    }
    else
    {
        stage = "denial contract";
        Require(IsDenied(list.RootElement, "Entities") && IsDenied(detail.RootElement, "Entity"));
        Console.WriteLine(prefix + "List 403, Retrieve 403, AccessDenied");
    }
    return 0;
}
catch (ReauthenticationRequiredException)
{
    Console.Error.WriteLine("Sign in again to continue. Run the probe to start a new authorization.");
    return 3;
}
catch
{
    Console.Error.WriteLine($"Proof failed at {stage}.");
    return 1;
}

async Task<string> GetCode(string state, string challenge, CancellationToken cancellationToken)
{
    var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var builder = WebApplication.CreateSlimBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls(callbackOrigin);
    await using var app = builder.Build();
    app.Use(async (context, next) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Host != new HostString("127.0.0.1", 4174))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await next(context);
    });
    app.MapGet("/callback", (HttpContext context) =>
    {
        var query = context.Request.Query;
        if (query["state"].Count != 1 || !string.Equals(query["state"][0], state, StringComparison.Ordinal))
            return Results.BadRequest("Authorization callback state did not match.");

        var response = new AuthorizeResponse(context.Request.QueryString.Value!);
        if (response.IsError || query["code"].Count != 1 || string.IsNullOrEmpty(response.Code))
        {
            context.Response.OnCompleted(() =>
            {
                received.TrySetException(new InvalidOperationException());
                return Task.CompletedTask;
            });
            return Results.Redirect("/complete");
        }

        context.Response.OnCompleted(() =>
        {
            received.TrySetResult(response.Code);
            return Task.CompletedTask;
        });
        return Results.Redirect("/complete");
    });
    app.MapGet("/complete", () => Results.Text("Authorization callback received. Return to the .NET probe."));
    await app.StartAsync(cancellationToken);

    stage = "browser authorization and callback";
    var authorize = new RequestUrl(new Uri(authority, "/connect/authorize").AbsoluteUri).CreateAuthorizeUrl(
        clientId: clientId, responseType: "code", scope: "warehouse.read offline_access", redirectUri: redirectUri,
        state: state, codeChallenge: challenge, codeChallengeMethod: "S256", prompt: "login");
    if (Environment.GetEnvironmentVariable("SAPI_PROBE_BROWSER_STDIO") == "1" && Console.IsOutputRedirected)
    {
        // The E2E driver consumes this launch URI on a private pipe and never writes it to evidence.
        Console.WriteLine($"AUTHORIZE {authorize}");
    }
    else
    {
        Console.WriteLine("Sign in using the synthetic account for this probe mode, then grant access.");
        using var browser = Process.Start(new ProcessStartInfo(authorize) { UseShellExecute = true });
    }
    return await received.Task.WaitAsync(cancellationToken);
}

static async Task<JsonDocument> PostWarehouse(HttpClient http, string action, object body, string token,
    HttpStatusCode expectedStatus)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/Warehouse/{action}");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    request.Content = JsonContent.Create(body, options: JsonSerializerOptions.Default);
    using var response = await http.SendAsync(request);
    Require(response.StatusCode == expectedStatus &&
        response.Content.Headers.ContentType?.MediaType == "application/json");
    return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
}

static bool IsFixture(JsonElement row) =>
    row.GetProperty("WarehouseId").GetString() == warehouseId &&
    row.GetProperty("Code").GetString() == "SAPI-DEMO" &&
    row.GetProperty("Name").GetString() == "Synthetic Warehouse";

static bool IsDenied(JsonElement body, string dataProperty)
{
    var error = body.GetProperty("Error");
    return error.GetProperty("Code").GetString() == "AccessDenied" &&
        error.GetProperty("Message").ValueKind == JsonValueKind.String && !body.TryGetProperty(dataProperty, out _);
}

static void Require(bool condition)
{
    if (!condition)
        throw new InvalidOperationException();
}
