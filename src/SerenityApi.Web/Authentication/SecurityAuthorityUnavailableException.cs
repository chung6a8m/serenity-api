using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace SerenityApi.Authentication;

internal sealed class SecurityAuthorityUnavailableException(Exception cause)
    : Exception("The security authority is temporarily unavailable.", cause)
{
    internal static bool IsSqlFailure(Exception exception) =>
        exception is SqlException or DbUpdateException { InnerException: SqlException };

    internal static async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception exception) when (IsSqlFailure(exception))
        {
            throw new SecurityAuthorityUnavailableException(exception);
        }
    }
}
