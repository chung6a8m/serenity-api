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
        if (export && !proofEnabled)
            throw new InvalidOperationException("OpenAPI export requires the Development authentication proof profile.");
        if (proofEnabled)
        {
            builder.Logging.AddFilter("OpenIddict", LogLevel.Warning);
            builder.Services.AddProofAuthentication();
        }

        await using var app = builder.Build();
        if (migrate)
        {
            BootstrapMigrations.Apply(app.Services);
            if (proofEnabled)
                await AuthenticationMigration.ApplyAsync(app.Services);
            return;
        }

        RowFieldsProvider.SetDefaultFrom(app.Services);
        app.InitializeLocalTexts();
        if (proofEnabled)
        {
            app.UseApiHttpBoundary();
            app.Use(async (context, next) =>
            {
                if (!context.Request.IsHttps)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                try
                {
                    await next(context);
                }
                catch (Exception exception) when (!context.Response.HasStarted &&
                    (context.Request.Path.StartsWithSegments("/connect") ||
                        context.Request.Path.StartsWithSegments("/Account")) &&
                    (exception is SecurityAuthorityUnavailableException || SecurityAuthorityUnavailableException.IsSqlFailure(exception)))
                {
                    app.Logger.LogWarning("SQL state was unavailable while processing an authentication request.");
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    await context.Response.WriteAsJsonAsync(new { error = "temporarily_unavailable" },
                        context.RequestAborted);
                }
            });
            app.UseCors();
        }

        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health/live", () => Results.Json(new { Status = "ok" },
            options: JSON.Defaults.Strict, contentType: "application/json"));
        if (proofEnabled)
        {
            app.MapControllers();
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
