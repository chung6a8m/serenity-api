using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

public static class AuthenticationMigration
{
    public static async Task ApplyAsync(IServiceProvider services, CancellationToken cancellationToken = default,
        bool seedProofClients = true)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        await database.Database.MigrateAsync(cancellationToken);

        var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        (string Name, string DisplayName)[] warehouseScopes =
        [
            (ProofAuthentication.WarehouseScope, "Read warehouse data"),
            (ProofAuthentication.WarehouseWriteScope, "Create, update or delete warehouse data")
        ];
        foreach (var warehouseScope in warehouseScopes)
        {
            if (await scopes.FindByNameAsync(warehouseScope.Name, cancellationToken) is not null)
                continue;
            await scopes.CreateAsync(new OpenIddictScopeDescriptor
            {
                Name = warehouseScope.Name,
                DisplayName = warehouseScope.DisplayName,
                Resources = { ProofAuthentication.WarehouseAudience }
            }, cancellationToken);
        }

        if (!seedProofClients)
            return;
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        (string ClientId, string DisplayName, string RedirectUri, string ApplicationType)[] clients =
        [
            (ProofAuthentication.ClientId, "SAPI proof client", ProofAuthentication.RedirectUri, ApplicationTypes.Web),
            (ProofAuthentication.WebProbeClientId, "SAPI web probe", ProofAuthentication.WebProbeRedirectUri, ApplicationTypes.Web),
            (ProofAuthentication.DotNetProbeClientId, "SAPI .NET probe", ProofAuthentication.DotNetProbeRedirectUri, ApplicationTypes.Native)
        ];

        var writePermission = Permissions.Prefixes.Scope + ProofAuthentication.WarehouseWriteScope;
        foreach (var client in clients)
        {
            var supportsRefresh = client.ClientId is ProofAuthentication.WebProbeClientId or ProofAuthentication.DotNetProbeClientId;
            var existing = await applications.FindByClientIdAsync(client.ClientId, cancellationToken);
            if (existing is not null)
            {
                var addRefresh = supportsRefresh &&
                    !await applications.HasPermissionAsync(existing, Permissions.GrantTypes.RefreshToken, cancellationToken);
                var addWrite = !await applications.HasPermissionAsync(existing, writePermission, cancellationToken);
                if (addRefresh || addWrite)
                {
                    var update = new OpenIddictApplicationDescriptor();
                    await applications.PopulateAsync(update, existing, cancellationToken);
                    if (addRefresh)
                        update.Permissions.Add(Permissions.GrantTypes.RefreshToken);
                    if (addWrite)
                        update.Permissions.Add(writePermission);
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
                    Permissions.Prefixes.Scope + ProofAuthentication.WarehouseScope,
                    writePermission
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange }
            };
            if (supportsRefresh)
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            await applications.CreateAsync(descriptor, cancellationToken);
        }
    }
}
