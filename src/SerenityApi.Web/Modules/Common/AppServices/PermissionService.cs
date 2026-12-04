using System.Security.Claims;
using SerenityApi.Administration;

namespace SerenityApi.AppServices;

public class PermissionService(ITwoLevelCache cache,
    ISqlConnections sqlConnections,
    ITypeSource typeSource,
    IUserAccessor userAccessor,
    IRolePermissionService rolePermissions,
    IHttpContextItemsAccessor? httpContextItemsAccessor = null,
    IOptions<PermissionServiceOptions>? options = null) :
    BasePermissionService<UserPermissionRow, UserRoleRow>(cache, sqlConnections, typeSource,
        userAccessor, rolePermissions, httpContextItemsAccessor, options)
{
    // the super admins come from the PermissionService:SuperAdmins setting, "admin" by default
    private readonly PermissionGeneration generation = new(sqlConnections, httpContextItemsAccessor);

    protected override string GetUserPermissionsCacheKey(ClaimsPrincipal user) =>
        generation.CacheKey(base.GetUserPermissionsCacheKey(user));

    protected override string GetUserRolesCacheKey(ClaimsPrincipal user) =>
        generation.CacheKey(base.GetUserRolesCacheKey(user));

    protected override TimeSpan GetUserPermissionsCacheDuration() => PermissionGeneration.CacheDuration;

    protected override TimeSpan GetUserRolesCacheDuration() => PermissionGeneration.CacheDuration;
}
