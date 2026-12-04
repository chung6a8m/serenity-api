using System.Buffers.Text;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Duende.IdentityModel.Client;
using SerenityApi.Sdk;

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
    var exchange = await http.RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
    {
        Address = tokenEndpoint,
        ClientId = clientId,
        ClientCredentialStyle = ClientCredentialStyle.PostBody,
        Code = code,
        CodeVerifier = verifier,
        RedirectUri = redirectUri
    });
    var session = new RefreshSession(ReadTokenSet(exchange), async previousRefresh =>
        ReadTokenSet(await http.RequestRefreshTokenAsync(new RefreshTokenRequest
        {
            Address = tokenEndpoint,
            ClientId = clientId,
            ClientCredentialStyle = ClientCredentialStyle.PostBody,
            RefreshToken = previousRefresh
        })));
    using var transport = new ApiTransport(authority, session.GetAccessTokenAsync, TimeSpan.FromSeconds(10));
    var api = new ApiClient(transport);

    var isReader = args[0] == "reader";
    var forceRefresh = args.Length == 2;
    if (forceRefresh)
    {
        stage = "refresh";
        var first = session.RefreshAccessTokenAsync();
        var second = session.RefreshAccessTokenAsync();
        Require(string.Equals(await first, await second, StringComparison.Ordinal));
    }

    var prefix = forceRefresh ? "Refresh succeeded. " : "";
    var listBody = new ListInput { Skip = 0, Take = 1, ExcludeTotalCount = false };
    var lookupBody = new WarehouseLookupRequest { Search = "SAPI-DEMO", Take = 1 };
    var detailBody = new RetrieveInput { EntityId = Guid.ParseExact(warehouseId, "D") };
    stage = "profile and sessions contract";
    var profile = await api.GetMeAsync();
    Require(profile.Subject.Length != 0 && profile.Permissions.Contains("Warehouse:Read") == isReader);
    var sessions = await api.ListSessionsAsync();
    Require(sessions.Entities.Count(entry => entry.IsCurrent) == 1);
    if (isReader)
    {
        stage = "List contract";
        var list = await api.WarehouseListAsync(listBody);
        Require(list.Skip == 0 && list.Take == 1 && list.TotalCount == 1 &&
            list.Entities is [var warehouse] && IsFixture(warehouse));
        stage = "Lookup contract";
        var lookup = await api.WarehouseLookupAsync(lookupBody);
        Require(lookup.Skip == 0 && lookup.Take == 1 && !lookup.More &&
            lookup.Entities is [var option] && option.WarehouseId == Guid.ParseExact(warehouseId, "D") &&
            option.Name == "Synthetic Warehouse");
        stage = "Retrieve contract";
        var detail = await api.WarehouseRetrieveAsync(detailBody);
        Require(IsFixture(detail.Entity) && detail.Entity.Note == "Synthetic note");
        stage = "field selection contract";
        var selected = await api.WarehouseRetrieveAsync(detailBody with { ExcludeColumns = new[] { "Note" } });
        Require(IsFixture(selected.Entity) && selected.Entity.Note is null);
        Console.WriteLine(prefix + "List 200, Lookup 200, Retrieve 200, synthetic fixture and field selection match");
    }
    else
    {
        stage = "denial contract";
        await ExpectDenied(() => api.WarehouseListAsync(listBody));
        await ExpectDenied(() => api.WarehouseLookupAsync(lookupBody));
        await ExpectDenied(() => api.WarehouseRetrieveAsync(detailBody));
        Console.WriteLine(prefix + "List 403, Lookup 403, Retrieve 403, AccessDenied");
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

static TokenSet ReadTokenSet(TokenResponse response)
{
    if (response.IsError || !string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
        string.IsNullOrEmpty(response.AccessToken) || string.IsNullOrEmpty(response.RefreshToken) ||
        response.ExpiresIn <= 0)
        throw new ReauthenticationRequiredException();
    return new TokenSet(response.AccessToken, response.RefreshToken, TimeSpan.FromSeconds(response.ExpiresIn));
}

static bool IsFixture(WarehouseRow row) =>
    row?.WarehouseId == Guid.ParseExact(warehouseId, "D") &&
    row.Code == "SAPI-DEMO" && row.Name == "Synthetic Warehouse";

static async Task ExpectDenied(Func<Task> action)
{
    try
    {
        await action();
    }
    catch (ApiError error) when (error.Status == HttpStatusCode.Forbidden &&
        error.ServiceError?.Code == "AccessDenied" && error.ServiceError.Message is not null)
    {
        return;
    }
    throw new InvalidOperationException();
}

static void Require(bool condition)
{
    if (!condition)
        throw new InvalidOperationException();
}
