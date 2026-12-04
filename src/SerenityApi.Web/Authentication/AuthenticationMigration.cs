using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

public static class AuthenticationMigration
{
    public static async Task ApplyAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await database.Database.MigrateAsync(cancellationToken);

        var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        if (await scopes.FindByNameAsync(ProofAuthentication.WarehouseScope, cancellationToken) is null)
        {
            await scopes.CreateAsync(new OpenIddictScopeDescriptor
            {
                Name = ProofAuthentication.WarehouseScope,
                DisplayName = "Read warehouse data",
                Resources = { ProofAuthentication.WarehouseAudience }
            }, cancellationToken);
        }

        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        (string ClientId, string DisplayName, string RedirectUri, string ApplicationType)[] clients =
        [
            (ProofAuthentication.ClientId, "SAPI proof client", ProofAuthentication.RedirectUri, ApplicationTypes.Web),
            (ProofAuthentication.WebProbeClientId, "SAPI web probe", ProofAuthentication.WebProbeRedirectUri, ApplicationTypes.Web),
            (ProofAuthentication.DotNetProbeClientId, "SAPI .NET probe", ProofAuthentication.DotNetProbeRedirectUri, ApplicationTypes.Native)
        ];

        foreach (var client in clients)
        {
            var supportsRefresh = client.ClientId is ProofAuthentication.WebProbeClientId or ProofAuthentication.DotNetProbeClientId;
            var existing = await applications.FindByClientIdAsync(client.ClientId, cancellationToken);
            if (existing is not null)
            {
                if (supportsRefresh && !await applications.HasPermissionAsync(existing, Permissions.GrantTypes.RefreshToken, cancellationToken))
                {
                    var update = new OpenIddictApplicationDescriptor();
                    await applications.PopulateAsync(update, existing, cancellationToken);
                    update.Permissions.Add(Permissions.GrantTypes.RefreshToken);
                    await applications.UpdateAsync(existing, update, cancellationToken);
                }
                continue;
            }

            var descriptor = new OpenIddictApplicationDescriptor
            {
                ApplicationType = client.ApplicationType,
                ClientId = client.ClientId,
                ClientType = ClientTypes.Public,
                DisplayName = client.DisplayName,
                RedirectUris = { new Uri(client.RedirectUri) },
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.ResponseTypes.Code,
                    Permissions.Prefixes.Scope + ProofAuthentication.WarehouseScope
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange }
            };
            if (supportsRefresh)
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            await applications.CreateAsync(descriptor, cancellationToken);
        }
    }
}
