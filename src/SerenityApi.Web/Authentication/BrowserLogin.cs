using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace SerenityApi.Authentication;

internal static class BrowserLogin
{
    internal const string ClaimType = "sapi_browser_login";

    internal static bool TryGetId(ClaimsPrincipal? principal, out Guid loginId) =>
        Guid.TryParseExact(principal?.FindFirstValue(ClaimType), "D", out loginId);

    internal static Task<bool> HasExpiredFamilyAsync(AuthDbContext database, Guid loginId, string subject,
        string clientId, DateTimeOffset now, CancellationToken cancellationToken) =>
        database.TokenFamilies.AnyAsync(family => family.BrowserLoginId == loginId &&
            family.Subject == subject && family.ClientId == clientId &&
            (family.IdleExpiresAt <= now || family.AbsoluteExpiresAt <= now), cancellationToken);
}
