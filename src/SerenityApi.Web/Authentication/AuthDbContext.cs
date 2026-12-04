using Microsoft.EntityFrameworkCore;

namespace SerenityApi.Authentication;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    internal const string Schema = "auth";
    internal DbSet<TokenFamily> TokenFamilies => Set<TokenFamily>();
    internal DbSet<BrowserLoginSession> BrowserLoginSessions => Set<BrowserLoginSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<BrowserLoginSession>().ToTable("BrowserLoginSessions");
        var family = modelBuilder.Entity<TokenFamily>();
        family.ToTable("TokenFamilies");
        family.Property(item => item.Subject).HasMaxLength(50);
        family.Property(item => item.ClientId).HasMaxLength(100);
        family.Property(item => item.AuthorizationId).HasMaxLength(100);
        family.HasIndex(item => new { item.BrowserLoginId, item.ClientId });
        family.HasIndex(item => new { item.Subject, item.SecurityRevision });
        family.HasIndex(item => new { item.CleanupAttempts, item.RevokedAt, item.Id })
            .HasFilter("[RevokedAt] IS NOT NULL AND [CleanupCompletedAt] IS NULL");
    }
}
