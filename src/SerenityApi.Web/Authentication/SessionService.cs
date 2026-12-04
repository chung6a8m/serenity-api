using Microsoft.EntityFrameworkCore;

namespace SerenityApi.Authentication;

public sealed class SessionService(AuthDbContext database, TimeProvider clock)
{
    internal Task<SessionInfo[]> ListAsync(string subject, long revision, Guid current, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return database.TokenFamilies.Where(family => family.Subject == subject && family.SecurityRevision == revision &&
                family.RevokedAt == null && family.IdleExpiresAt > now && family.AbsoluteExpiresAt > now)
            .OrderByDescending(family => family.Id == current)
            .ThenByDescending(family => family.LastSeenAt ?? family.CreatedAt).ThenBy(family => family.Id)
            .Select(family => new SessionInfo(family.Id, family.Id == current, family.CreatedAt,
                family.LastSeenAt ?? family.CreatedAt, family.AbsoluteExpiresAt, family.ClientId))
            .ToArrayAsync(cancellationToken);
    }

    internal async Task<bool> RevokeAsync(string subject, long revision, Guid id, CancellationToken cancellationToken)
    {
        var target = database.TokenFamilies.Where(family => family.Id == id && family.Subject == subject);
        var now = clock.GetUtcNow();
        return await target.Where(family => family.RevokedAt == null && family.SecurityRevision == revision)
                .ExecuteUpdateAsync(setters => setters.SetProperty(family => family.RevokedAt, now), cancellationToken) > 0 ||
            await target.AnyAsync(family => family.SecurityRevision == null || family.SecurityRevision <= revision, cancellationToken);
    }

    internal async Task EndBrowserLoginAsync(BrowserLogin login, string subject, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.BrowserLoginSessions.Where(session => session.Id == login.Id && session.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAt, now), cancellationToken);
        await database.TokenFamilies.Where(family => family.Subject == subject && family.BrowserLoginId == login.Id &&
                family.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(family => family.RevokedAt, now), cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
    }
}

internal sealed record SessionInfo(Guid SessionId, bool IsCurrent, DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt, DateTimeOffset AbsoluteExpiresAt, string ClientId);
