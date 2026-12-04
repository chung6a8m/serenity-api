using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

internal sealed class TokenFamilyCleanup(AuthDbContext database, IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens, TimeProvider clock, ILogger<TokenFamilyCleanup> logger)
{
    internal Task<Guid[]> GetPendingAsync(CancellationToken cancellationToken) =>
        database.TokenFamilies.Where(family => family.RevokedAt != null && family.CleanupCompletedAt == null)
            .OrderBy(family => family.CleanupAttempts).ThenBy(family => family.RevokedAt).ThenBy(family => family.Id)
            .Select(family => family.Id).Take(32).ToArrayAsync(cancellationToken);

    internal async Task RunAsync(Guid id, CancellationToken cancellationToken)
    {
        var pending = database.TokenFamilies.Where(family =>
            family.Id == id && family.RevokedAt != null && family.CleanupCompletedAt == null);
        try
        {
            var authorizationId = await pending.Select(family => family.AuthorizationId)
                .SingleOrDefaultAsync(cancellationToken);
            if (authorizationId is null)
                return;

            await pending.ExecuteUpdateAsync(setters => setters
                .SetProperty(family => family.CleanupAttempts, family => family.CleanupAttempts + 1), cancellationToken);

            var authorization = await authorizations.FindByIdAsync(authorizationId, cancellationToken);
            var authorizationClosed = authorization is null ||
                await authorizations.HasStatusAsync(authorization, Statuses.Revoked, cancellationToken) ||
                await authorizations.TryRevokeAsync(authorization, cancellationToken);

            await tokens.RevokeByAuthorizationIdAsync(authorizationId, cancellationToken);
            if (authorizationClosed)
            {
                var now = clock.GetUtcNow();
                await pending.ExecuteUpdateAsync(setters => setters
                    .SetProperty(family => family.CleanupCompletedAt, now), cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            logger.LogWarning("OpenIddict cleanup could not finish for a blocked token family. It remains pending.");
        }
    }
}

internal sealed class TokenFamilyCleanupWorker(IServiceScopeFactory scopes, ILogger<TokenFamilyCleanupWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var cleanup = scope.ServiceProvider.GetRequiredService<TokenFamilyCleanup>();
                foreach (var id in await cleanup.GetPendingAsync(stoppingToken))
                {
                    // Isolate tracked protocol entities and failed writes from the next family.
                    await using var itemScope = scopes.CreateAsyncScope();
                    await itemScope.ServiceProvider.GetRequiredService<TokenFamilyCleanup>().RunAsync(id, stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
            {
                logger.LogWarning("Could not read or update the token family cleanup queue.");
            }
        }
    }
}
