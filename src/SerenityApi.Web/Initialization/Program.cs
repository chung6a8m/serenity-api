using Microsoft.Data.SqlClient;
using Serenity.Extensions.DependencyInjection;
using SerenityApi.Authentication;
using SerenityApi.Initialization;
using System.Data.Common;

namespace SerenityApi;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        const string migrateCommand = "--migrate";
        const string exportCommand = "--export-openapi";
        var migrate = args is [migrateCommand, ..];
        var export = args is [exportCommand, ..];
        if (export && args.Length < 2)
            throw new ArgumentException("--export-openapi requires an output file.");
        var builder = WebApplication.CreateBuilder(migrate ? args[1..] : export ? args[2..] : args);
        DbProviderFactories.RegisterFactory("Microsoft.Data.SqlClient", SqlClientFactory.Instance);
        builder.Services.AddBootstrapServices(builder.Configuration);
        var proofEnabled = builder.Environment.IsDevelopment() &&
            builder.Configuration.GetValue<bool>("Authentication:EnableProofClient");
        var managedEnabled = builder.Configuration.GetValue<bool>("Authentication:EnableManagedHost");
        if (managedEnabled && proofEnabled)
            throw new InvalidOperationException("Choose one authentication host profile.");
        using var managedKeys = managedEnabled
            ? ManagedAuthenticationKeys.Load(builder.Configuration.GetSection("Authentication:Keys")) : null;
        var managedClient = managedEnabled ? AuthenticationMigration.ReadManagedClient(builder.Configuration) : null;
        string? managedBrowserOrigin = null;
        if (managedEnabled && builder.Configuration.GetValue<bool>("Authentication:Client:EnableBrowserCors"))
        {
            var redirect = managedClient?.RedirectUris.Single()
                ?? throw new InvalidOperationException("Managed browser CORS requires a configured HTTPS client callback.");
            managedBrowserOrigin = new UriBuilder(redirect.Scheme, redirect.IdnHost, redirect.IsDefaultPort ? -1 : redirect.Port)
                .Uri.GetLeftPart(UriPartial.Authority);
        }
        var authenticationEnabled = proofEnabled || managedEnabled;
        if (export && !proofEnabled)
            throw new InvalidOperationException("OpenAPI export requires the Development authentication proof profile.");
        if (authenticationEnabled)
        {
            builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
            builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.None);
            builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics", LogLevel.None);
            builder.Logging.AddFilter("Microsoft.AspNetCore.HttpLogging", LogLevel.None);
            builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
            builder.Logging.AddFilter("OpenIddict", LogLevel.None);
            builder.Logging.AddFilter("Microsoft.IdentityModel", LogLevel.None);
            builder.Services.AddSingleton<OperationsHealth>();
            builder.Services.AddProofAuthentication(managedKeys, proofEnabled, managedClient, managedBrowserOrigin);
        }

        await using var app = builder.Build();
        if (migrate)
        {
            BootstrapMigrations.Apply(app.Services);
            if (authenticationEnabled)
                await AuthenticationMigration.ApplyAsync(app.Services, seedProofClients: proofEnabled);
            return;
        }

        managedKeys?.ValidateKeyRing(app.Services);
        RowFieldsProvider.SetDefaultFrom(app.Services);
        app.InitializeLocalTexts();
        if (authenticationEnabled)
        {
            var operationsHealth = app.Services.GetRequiredService<OperationsHealth>();
            app.UseApiHttpBoundary();
            app.Use(async (context, next) =>
            {
                if (!context.Request.IsHttps)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                if (managedKeys is not null && (!managedKeys.ActiveCertificatesAreValid() ||
                    (context.Request.Path.StartsWithSegments("/Account") ||
                        context.Request.Path.StartsWithSegments("/connect/authorize")) &&
                    !operationsHealth.KeysReady(managedKeys, app.Services)))
                {
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }

                try
                {
                    await next(context);
                }
                catch (Exception exception) when (!context.Response.HasStarted && !ApiHttpBoundary.AppliesTo(context) &&
                    !context.RequestAborted.IsCancellationRequested)
                {
                    var unavailable = exception is SecurityAuthorityUnavailableException ||
                        SecurityAuthorityUnavailableException.IsSqlFailure(exception);
                    app.Logger.LogWarning("Authentication request {TraceId} failed with {FailureCategory}.",
                        context.TraceIdentifier, unavailable ? "SecurityAuthorityUnavailable" : exception.GetType().Name);
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.StatusCode = unavailable ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;
                    await context.Response.WriteAsJsonAsync(new { error = unavailable ? "temporarily_unavailable" : "server_error" },
                        context.RequestAborted);
                }

                var endpoint = (context.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText?.TrimStart('/');
                if (endpoint?.StartsWith("Account/", StringComparison.OrdinalIgnoreCase) == true ||
                    endpoint?.StartsWith("connect/", StringComparison.OrdinalIgnoreCase) == true)
                {
                    app.Logger.LogInformation("Authentication endpoint {Endpoint} returned {StatusCode} for request {TraceId}.",
                        endpoint, context.Response.StatusCode, context.TraceIdentifier);
                }
            });
            app.UseCors();
        }

        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health/live", (HttpContext context) => OperationsHealth.ProbeResponse(context, true)).ShortCircuit();
        if (authenticationEnabled)
        {
            app.MapGet("/health/ready", async (HttpContext context, OperationsHealth health) =>
            {
                var ready = await health.DatabaseReadyAsync(context.RequestAborted);
                if (ready && managedKeys is not null)
                    ready = health.KeysReady(managedKeys, app.Services);
                if (ready && managedClient is not null)
                    ready = await health.ManagedClientReadyAsync(managedClient, context.RequestServices, context.RequestAborted);
                return OperationsHealth.ProbeResponse(context, ready);
            }).ShortCircuit();
            app.MapControllers();
        }
        if (proofEnabled)
        {
            app.MapGet("/openapi/warehouse-proof.json", () => Results.Stream(
                typeof(Program).Assembly.GetManifestResourceStream("WarehouseProof.OpenApi")!, "application/json"));
            app.MapGet("/openapi/api-v1.json", async () =>
                Results.Text(await ApiOpenApiDocument.BuildJsonAsync(app), "application/json"));
        }
        if (export)
        {
            await File.WriteAllTextAsync(args[1], await ApiOpenApiDocument.BuildJsonAsync(app));
            return;
        }
        await app.RunAsync();
    }
}
