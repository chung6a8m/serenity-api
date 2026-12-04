using OpenIddict.Abstractions;
using System.Security.Claims;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

internal static class WarehouseWriteGuard
{
    internal static async Task EnsureAsync(IUnitOfWork unitOfWork, ClaimsPrincipal user, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var subject = user.GetClaim(Claims.Subject);
        if (user.Identity?.IsAuthenticated != true ||
            !AccountRevision.TryReadSubject(subject, out var userId) ||
            user.FindFirstValue(ClaimTypes.NameIdentifier) != subject ||
            !AccountRevision.TryRead(user, out var revision) ||
            !Guid.TryParseExact(user.GetClaim(TokenFamily.IdClaim), "D", out var familyId) ||
            user.GetExpirationDate() is not { } accessExpiresAt)
        {
            throw InvalidToken();
        }

        // Read the two authoritative rows on the Serenity transaction, account first.
        // HOLDLOCK keeps shared locks through the same commit as the Warehouse write.
        var familyExpiresAt = await SecurityAuthorityUnavailableException.ReadAsync(async () =>
        {
            var connection = unitOfWork.Connection;
            await connection.EnsureOpenAsync(cancellationToken);
            if (!unitOfWork.HasStartedTransaction || connection.GetCurrentActualTransaction() is null)
                throw new InvalidOperationException("Warehouse writes require an active SQL transaction.");

            var activeRevision = (await SqlMapper.QueryAsync<long?>(connection, """
                SELECT SecurityRevision FROM dbo.Users WITH (HOLDLOCK)
                WHERE UserId = @userId AND IsActive = 1
                """, new { userId }, cancellationToken: cancellationToken)).SingleOrDefault();
            if (activeRevision != revision)
                return null;

            return (await SqlMapper.QueryAsync<DateTimeOffset?>(connection, """
                SELECT CASE WHEN IdleExpiresAt < AbsoluteExpiresAt THEN IdleExpiresAt ELSE AbsoluteExpiresAt END
                FROM auth.TokenFamilies WITH (HOLDLOCK)
                WHERE Id = @familyId AND Subject = @subject AND SecurityRevision = @revision AND RevokedAt IS NULL
                """, new { familyId, subject, revision }, cancellationToken: cancellationToken)).SingleOrDefault();
        });

        var now = clock.GetUtcNow();
        if (accessExpiresAt <= now || familyExpiresAt is null || familyExpiresAt <= now)
            throw InvalidToken();
    }

    private static ValidationError InvalidToken() =>
        new("NotLoggedIn", null, "A valid bearer token is required.");
}
