using Microsoft.AspNetCore.Identity;
using SerenityApi.Administration;
using System.Security.Cryptography;

namespace SerenityApi.AppServices;

public sealed class UserCredentials(
    ISqlConnections connections,
    IUserRetrieveService users,
    ITwoLevelCache cache,
    ITextLocalizer localizer)
{
    public const int MaximumPasswordLength = 1024;
    internal const int HashColumnLength = 256;
    private const string ModernPrefix = "v1$";
    private const int LegacyHashLength = 86;
    private static readonly UserRow DummyUser = new();
    private static readonly PasswordHasher<UserRow> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword(DummyUser, Guid.NewGuid().ToString("N"));
    private readonly Lock throttleLock = new();
    private static UserRow.RowFields Fields => UserRow.Fields;

    private const string CredentialMatches = """
        UserId = @UserId AND IsActive = @IsActive AND SecurityRevision = @SecurityRevision
        AND CONVERT(varbinary(max), Source) = CONVERT(varbinary(max), @Source)
        AND CONVERT(varbinary(max), Username) = CONVERT(varbinary(max), @Username)
        AND DATALENGTH(PasswordHash) = DATALENGTH(@PasswordHash)
        AND CONVERT(varbinary(max), PasswordHash) = CONVERT(varbinary(max), @PasswordHash)
        AND DATALENGTH(PasswordSalt) = DATALENGTH(@PasswordSalt)
        AND CONVERT(varbinary(max), PasswordSalt) = CONVERT(varbinary(max), @PasswordSalt)
        """;

    // A trusted caller is responsible for authorizing and initiating reset.
    public bool SetPassword(int userId, string password)
    {
        ValidateNewPassword(password);
        var user = FindById(userId);
        return user is not null && IsLocalSource(user.Source) && ReplacePassword(user, password, revokeSessions: true);
    }

    public bool ChangePassword(int userId, string currentPassword, string newPassword, long? expectedRevision = null)
    {
        ValidateNewPassword(newPassword);
        var user = FindById(userId);
        if (user is not { IsActive: 1 } || !IsLocalSource(user.Source) ||
            (expectedRevision.HasValue && user.SecurityRevision != expectedRevision))
            return false;

        if (!CheckAttempt(userId) ||
            VerifyPassword(user, currentPassword) == PasswordVerificationResult.Failed ||
            !ReplacePassword(user, newPassword, revokeSessions: true))
            return false;

        ResetAttempts(userId);
        return true;
    }

    public async Task<UserDefinition?> GetAccountAsync(int userId, CancellationToken cancellationToken)
    {
        using var connection = connections.NewFor<UserRow>();
        var user = await connection.TryByIdAsync<UserRow>(userId, query => SelectAccount(query), cancellationToken);
        return user is null ? null : UserRetrieveService.CreateDefinition(user);
    }

    // Serenity's cached counter is a read/increment/write sequence. Serialize it across requests.
    internal bool CheckAttempt(int? userId, string normalizedUsername = "")
    {
        var key = userId is { } id ? AccountThrottleKey(id) : "ValidateUser:Unknown:" + normalizedUsername;
        lock (throttleLock)
            return GetThrottler(key).Check();
    }

    internal void ResetAttempts(int userId)
    {
        lock (throttleLock)
            GetThrottler(AccountThrottleKey(userId)).Reset();
    }

    private static string AccountThrottleKey(int userId) => "ValidateUser:Id:" + userId.ToInvariant();

    private Throttler GetThrottler(string key) => new(cache.Memory, key, TimeSpan.FromMinutes(30), 50);

    internal UserRow? FindByUsername(string normalizedUsername)
    {
        using var connection = connections.NewFor<UserRow>();
        return connection.TryFirst<UserRow>(query => SelectAccount(query)
            .Select(Fields.PasswordHash).Where(Fields.NormalizedUsername == normalizedUsername));
    }

    private UserRow? FindById(int userId)
    {
        using var connection = connections.NewFor<UserRow>();
        return connection.TryById<UserRow>(userId, query => SelectAccount(query).Select(Fields.PasswordHash));
    }

    private static SqlQuery SelectAccount(SqlQuery query) => query.Select(
        Fields.UserId, Fields.Username, Fields.DisplayName, Fields.Email, Fields.UserImage, Fields.IsActive,
        Fields.Source, Fields.PasswordSalt, Fields.UpdateDate, Fields.LastDirectoryUpdate, Fields.SecurityRevision);

    internal static bool IsLocalSource(string? source) => source is "site" or "sign";

    internal static PasswordVerificationResult VerifyPassword(UserRow? user, string password)
    {
        if (user is { IsActive: 1, PasswordHash: { } hash } && IsLocalSource(user.Source))
        {
            if (user.PasswordSalt == "" && hash.StartsWith(ModernPrefix, StringComparison.Ordinal))
            {
                var payload = hash[ModernPrefix.Length..];
                Span<byte> decoded = stackalloc byte[HashColumnLength];
                if (Convert.TryFromBase64String(payload, decoded, out var size) && size > 0 && decoded[0] == 1 &&
                    string.Equals(Convert.ToBase64String(decoded[..size]), payload, StringComparison.Ordinal))
                    return Hasher.VerifyHashedPassword(user, payload, password);
            }
            else if (hash.Length == LegacyHashLength && user.PasswordSalt is { Length: > 0 } salt &&
                salt != "unassigned" && MatchesLegacyPassword(hash, password, salt))
                return PasswordVerificationResult.SuccessRehashNeeded;
        }

        // Apply a KDF cost to misses and legacy mismatches as well.
        Hasher.VerifyHashedPassword(DummyUser, DummyHash, password);
        return PasswordVerificationResult.Failed;
    }

    internal bool TryRehashPassword(UserRow observed, string password) =>
        VerifyPassword(observed, password) == PasswordVerificationResult.SuccessRehashNeeded &&
        ReplacePassword(observed, password, revokeSessions: false);

    internal bool IsCurrent(UserRow observed)
    {
        using var connection = connections.NewFor<UserRow>();
        return SqlMapper.Query<int>(connection, "SELECT 1 FROM Users WHERE " + CredentialMatches, new
        {
            observed.UserId, observed.IsActive, observed.Source, observed.Username,
            observed.PasswordHash, observed.PasswordSalt, observed.SecurityRevision
        }).Any();
    }

    private bool ReplacePassword(UserRow observed, string password, bool revokeSessions)
    {
        using var connection = connections.NewFor<UserRow>();
        using var unitOfWork = new UnitOfWork(connection);
        // A revision change queues protocol cleanup through the Users trigger in this transaction.
        var rows = SqlMapper.Execute(connection, """
            UPDATE Users SET PasswordHash = @NewHash, PasswordSalt = '',
                SecurityRevision = SecurityRevision + @RevisionIncrement WHERE
            """ + " " + CredentialMatches, new
        {
            observed.UserId, observed.IsActive, observed.Source, observed.Username,
            observed.PasswordHash, observed.PasswordSalt, observed.SecurityRevision,
            NewHash = MakeHash(observed, password), RevisionIncrement = revokeSessions ? 1 : 0
        });
        if (rows != 1)
            return false;

        unitOfWork.Commit();
        users.RemoveCachedUser(observed.UserId!.Value.ToInvariant(), observed.Username!, cache);
        return true;
    }

    private static string MakeHash(UserRow user, string password) => ModernPrefix + Hasher.HashPassword(user, password);

    private static bool MatchesLegacyPassword(string hash, string password, string salt)
    {
        var derived = UserHelper.CalculateHash(password, salt);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(derived.ToUpperInvariant()),
            Encoding.UTF8.GetBytes(hash.ToUpperInvariant()));
    }

    private void ValidateNewPassword(string password)
    {
        UserHelper.ValidatePassword(password, localizer);
        if (password.Length > MaximumPasswordLength)
            throw new ValidationError("PasswordLength", "Password", "The password exceeds the maximum length.");
    }
}
