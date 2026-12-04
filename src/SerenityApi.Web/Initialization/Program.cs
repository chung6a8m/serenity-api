using Microsoft.Data.SqlClient;
using Serenity.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using SerenityApi.Authentication;
using SerenityApi.Initialization;
using System.Data.Common;

namespace SerenityApi;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        const string migrateCommand = "--migrate";
        var migrate = args is [migrateCommand, ..];
        var builder = WebApplication.CreateBuilder(migrate ? args[1..] : args);
        DbProviderFactories.RegisterFactory("Microsoft.Data.SqlClient", SqlClientFactory.Instance);
        builder.Services.AddBootstrapServices(builder.Configuration);
        var proofEnabled = builder.Environment.IsDevelopment() &&
            builder.Configuration.GetValue<bool>("Authentication:EnableProofClient");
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
                    (context.Request.Path.StartsWithSegments("/connect") || context.Request.Path.StartsWithSegments("/api/v1") ||
                        context.Request.Path.StartsWithSegments("/Account")) &&
                    exception is SqlException or DbUpdateException { InnerException: SqlException })
                {
                    app.Logger.LogWarning("SQL state was unavailable while processing an authentication or API request.");
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    if (context.Request.Path.StartsWithSegments("/api/v1"))
                    {
                        await context.Response.WriteAsJsonAsync(new ServiceResponse
                        {
                            Error = new ServiceError
                            {
                                Code = "SecurityAuthorityUnavailable",
                                Message = "A required data store is temporarily unavailable."
                            }
                        }, JSON.Defaults.Strict, context.RequestAborted);
                    }
                    else
                    {
                        await context.Response.WriteAsJsonAsync(new { error = "temporarily_unavailable" },
                            context.RequestAborted);
                    }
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
        }
        await app.RunAsync();
    }
}
