using System.Data;

namespace SerenityApi.Administration;

internal static class AdministrationAudit
{
    internal static Task RecordAsync(IDbConnection connection, int actorUserId, int targetId, string operation,
        string correlation, IEnumerable<string> fieldNames, CancellationToken cancellationToken)
    {
        var changedFields = string.Join(',', fieldNames);
        var correlationId = correlation.Length <= 128 ? correlation : correlation[..128];
        return SqlMapper.ExecuteAsync(connection, """
            INSERT dbo.AdministrationAudit (ActorUserId, TargetId, Operation, ChangedFields, CorrelationId)
            VALUES (@actorUserId, @targetId, @operation, @changedFields, @correlationId);
            """, new { actorUserId, targetId, operation, changedFields, correlationId }, cancellationToken: cancellationToken);
    }
}
