using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

public static class AuthenticationMigration
{
    public static async Task ApplyAsync(IServiceProvider services, CancellationToken cancellationToken = default,
        bool seedProofClients = true)
    {
        var managedClient = seedProofClients ? null : ReadManagedClient(services.GetRequiredService<IConfiguration>());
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

        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        if (!seedProofClients)
        {
            if (managedClient is not null)
                await RegisterManagedClientAsync(applications, managedClient, cancellationToken);
            return;
        }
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

    internal static OpenIddictApplicationDescriptor? ReadManagedClient(IConfiguration configuration)
    {
        var section = configuration.GetSection("Authentication:Client");
        var id = section["Id"];
        var redirectUri = section["RedirectUri"];
        if (id is null && redirectUri is null)
            return null;

        if (id is not { Length: > 0 and <= 100 } ||
            id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.' or '_' or '~')) ||
            id is ProofAuthentication.ClientId or ProofAuthentication.WebProbeClientId or ProofAuthentication.DotNetProbeClientId ||
            !Uri.TryCreate(redirectUri, UriKind.Absolute, out var redirect) || redirect.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(redirect.Host) || !string.IsNullOrEmpty(redirect.UserInfo) ||
            !string.IsNullOrEmpty(redirect.Fragment) || redirect.OriginalString.Contains('*'))
        {
            throw new InvalidOperationException("Managed authentication client requires an allowed ID and an exact HTTPS redirect URI.");
        }

        return new OpenIddictApplicationDescriptor
        {
            ApplicationType = ApplicationTypes.Web,
            ClientId = id,
            ClientType = ClientTypes.Public,
            DisplayName = id,
            RedirectUris = { redirect },
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode, Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + ProofAuthentication.WarehouseScope,
                Permissions.Prefixes.Scope + ProofAuthentication.WarehouseWriteScope
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange }
        };
    }

    private static async Task RegisterManagedClientAsync(IOpenIddictApplicationManager applications,
        OpenIddictApplicationDescriptor desired, CancellationToken cancellationToken)
    {
        var existing = await applications.FindByClientIdAsync(desired.ClientId!, cancellationToken);
        if (existing is null)
        {
            await applications.CreateAsync(desired, cancellationToken);
            return;
        }

        if (!await RegistrationMatchesAsync(applications, existing, desired, cancellationToken))
        {
            throw new InvalidOperationException("The registered managed client differs from the requested security settings.");
        }
    }

    internal static async Task<bool> IsManagedClientRegistrationValidAsync(IOpenIddictApplicationManager applications,
        OpenIddictApplicationDescriptor desired, CancellationToken cancellationToken)
    {
        var existing = await applications.FindByClientIdAsync(desired.ClientId!, cancellationToken);
        return existing is not null && await RegistrationMatchesAsync(applications, existing, desired, cancellationToken);
    }

    private static async Task<bool> RegistrationMatchesAsync(IOpenIddictApplicationManager applications, object existing,
        OpenIddictApplicationDescriptor desired, CancellationToken cancellationToken)
    {
        var registered = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(registered, existing, cancellationToken);
        return string.Equals(registered.ApplicationType, desired.ApplicationType, StringComparison.Ordinal) &&
            string.Equals(registered.ClientType, desired.ClientType, StringComparison.Ordinal) &&
            registered.RedirectUris.Count == 1 && string.Equals(registered.RedirectUris.Single().OriginalString,
                desired.RedirectUris.Single().OriginalString, StringComparison.Ordinal) &&
            registered.Permissions.SetEquals(desired.Permissions) && registered.Requirements.SetEquals(desired.Requirements);
    }
}
