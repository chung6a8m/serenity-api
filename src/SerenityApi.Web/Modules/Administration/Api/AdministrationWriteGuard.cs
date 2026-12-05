using SerenityApi.Authentication;
using System.Security.Claims;

namespace SerenityApi.Administration;

internal sealed class AdministrationWriteGuard(TargetPermissionEvaluator evaluator, TimeProvider clock)
{
    internal static void LockAdministration(IUnitOfWork unitOfWork)
    {
        var connection = unitOfWork.Connection;
        connection.EnsureOpen();
        if (!unitOfWork.HasStartedTransaction || connection.GetCurrentActualTransaction() is null)
            throw new InvalidOperationException("Administration mutations require a SQL transaction.");
        SqlMapper.Execute(connection, """
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = N'SerenityApi.Administration',
                @LockMode = N'Exclusive', @LockOwner = N'Transaction';
            IF @result < 0 THROW 51021, 'Could not acquire the administration transaction lock.', 1;
            """);
    }

    internal async Task EnsureAsync(IUnitOfWork unitOfWork, ClaimsPrincipal caller, bool credentials,
        CancellationToken cancellationToken)
    {
        LockAdministration(unitOfWork);
        await WarehouseWriteGuard.EnsureAsync(unitOfWork, caller, clock, cancellationToken);
        await SecurityAuthorityUnavailableException.ReadAsync(async () =>
        {
            await SqlMapper.QueryAsync<long>(unitOfWork.Connection,
                "SELECT Generation FROM dbo.PermissionGeneration WITH (HOLDLOCK) WHERE Id = 1",
                cancellationToken: cancellationToken);
            return true;
        });
        var permissions = evaluator.ForPrincipal(caller);
        if (!permissions.HasPermission(PermissionKeys.Security) ||
            (credentials && !permissions.HasPermission(PermissionKeys.Credentials)))
            throw new ValidationError("AccessDenied", null, "The requested administration operation is forbidden.");
    }
}
