using Microsoft.Data.SqlClient;
using Serenity.Extensions.DependencyInjection;
using SerenityApi.Initialization;
using System.Data.Common;

namespace SerenityApi;

public partial class Program
{
    public static void Main(string[] args)
    {
        const string migrateCommand = "--migrate";
        var migrate = args is [migrateCommand, ..];
        var builder = WebApplication.CreateBuilder(migrate ? args[1..] : args);
        DbProviderFactories.RegisterFactory("Microsoft.Data.SqlClient", SqlClientFactory.Instance);
        builder.Services.AddBootstrapServices(builder.Configuration);

        using var app = builder.Build();
        if (migrate)
        {
            BootstrapMigrations.Apply(app.Services);
            return;
        }

        RowFieldsProvider.SetDefaultFrom(app.Services);
        app.InitializeLocalTexts();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health/live", () => Results.Json(new { Status = "ok" },
            options: JSON.Defaults.Strict, contentType: "application/json"));
        app.MapControllers();
        app.Run();
    }
}
