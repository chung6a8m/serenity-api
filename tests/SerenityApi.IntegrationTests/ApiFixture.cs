using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using SerenityApi.Initialization;
using Xunit;

namespace SerenityApi.IntegrationTests;

public sealed class ApiFixture : IAsyncLifetime
{
    private string? adminConnectionString;
    private bool databaseCreated;

    public string DatabaseName { get; } = $"SapiBootstrap_{Guid.NewGuid():N}";

    public string ConnectionString { get; private set; } = "";

    internal WebApplicationFactory<Program> Host { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var serverConnection = Environment.GetEnvironmentVariable("SAPI_SQL_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(serverConnection))
            throw new InvalidOperationException("Set SAPI_SQL_TEST_CONNECTION for a synthetic SQL Server with database creation rights.");

        var builder = new SqlConnectionStringBuilder(serverConnection) { InitialCatalog = "master" };
        adminConnectionString = builder.ConnectionString;

        await using var connection = new SqlConnection(adminConnectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE [{DatabaseName}]";
        await command.ExecuteNonQueryAsync();
        databaseCreated = true;

        builder.InitialCatalog = DatabaseName;
        ConnectionString = builder.ConnectionString;
        Host = CreateHost();
        BootstrapMigrations.Apply(Host.Services);
    }

    public HttpClient CreateClient() => Host.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    internal WebApplicationFactory<Program> CreateHost() => new BootstrapHost(ConnectionString);

    private sealed class BootstrapHost(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default:ConnectionString"] = connectionString,
                    ["ConnectionStrings:Default:ProviderName"] = "Microsoft.Data.SqlClient"
                }));
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Host is not null)
                await Host.DisposeAsync();
        }
        finally
        {
            if (databaseCreated)
            {
                using var fixtureConnection = new SqlConnection(ConnectionString);
                SqlConnection.ClearPool(fixtureConnection);
                await using var connection = new SqlConnection(adminConnectionString);
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = $"ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{DatabaseName}];";
                await command.ExecuteNonQueryAsync();
            }
        }
    }
}
