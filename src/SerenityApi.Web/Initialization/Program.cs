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
                if (context.Request.IsHttps)
                    await next(context);
                else
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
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
