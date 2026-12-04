using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using SerenityApi.Administration;
using SerenityApi.Warehouse;
using System.Security.Claims;

namespace SerenityApi.Authentication;

[Authorize(AuthenticationSchemes = BearerScheme)]
[EnableCors(ProofAuthentication.SessionCorsPolicy)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class MeController(ISqlConnections connections, IPermissionService permissions) : Controller
{
    private const string BearerScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;

    [HttpGet("/api/v1/me")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountRevision.TryReadSubject(subject, out var userId) ||
            !AccountRevision.TryRead(User, out var revision))
            return ApiBearer.InvalidTokenChallenge();

        using var connection = connections.NewFor<UserRow>();
        var fields = UserRow.Fields;
        var user = await SecurityAuthorityUnavailableException.ReadAsync(() =>
            connection.TryByIdAsync<UserRow>(userId, query =>
                query.Select(fields.DisplayName, fields.IsActive, fields.SecurityRevision), cancellationToken));
        if (user is not { IsActive: 1, DisplayName: not null } || user.SecurityRevision != revision)
            return ApiBearer.InvalidTokenChallenge();

        var canReadWarehouse = User.HasScope(ProofAuthentication.WarehouseScope) &&
            permissions.HasPermission(WarehousePermissionKeys.Read);
        var profile = new MeResponse(subject!, user.DisplayName, canReadWarehouse ? [WarehousePermissionKeys.Read] : []);
        return new JsonResult(profile, JSON.Defaults.Strict);
    }

    private sealed record MeResponse(string Subject, string DisplayName, string[] Permissions);
}
