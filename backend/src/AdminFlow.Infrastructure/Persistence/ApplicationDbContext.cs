using AdminFlow.Domain.Common;
using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence.Converters;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

/// <summary>
/// Primary EF Core database context: ASP.NET Core Identity tables plus the AdminFlow
/// business model. Entity mappings live in <c>Persistence/Configurations</c>.
/// </summary>
public sealed class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    private const string CreatedAtProperty = nameof(AuditableEntity.CreatedAt);
    private const string UpdatedAtProperty = nameof(AuditableEntity.UpdatedAt);

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity's own mappings first, so the configurations below can refine them.
        base.OnModelCreating(modelBuilder);

        // Shorter, schema-friendly names than the default AspNet* tables.
        // Users and Roles are named in their own configuration classes.
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("UserRoles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("RoleClaims");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // SQL Server datetime2 has no time zone; every DateTime in AdminFlow is UTC,
        // so values read back are marked DateTimeKind.Utc.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    /// <summary>
    /// Sets <c>CreatedAt</c> on insert and <c>UpdatedAt</c> on insert and update for
    /// every tracked entity that has these properties (business entities, refresh
    /// tokens, users and roles), and prevents <c>CreatedAt</c> from being overwritten.
    /// </summary>
    private void ApplyAuditTimestamps()
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var entry in ChangeTracker.Entries())
        {
            var hasCreatedAt = entry.Metadata.FindProperty(CreatedAtProperty) is not null;
            var hasUpdatedAt = entry.Metadata.FindProperty(UpdatedAtProperty) is not null;

            switch (entry.State)
            {
                case EntityState.Added:
                    if (hasCreatedAt)
                    {
                        entry.Property(CreatedAtProperty).CurrentValue = utcNow;
                    }

                    if (hasUpdatedAt)
                    {
                        entry.Property(UpdatedAtProperty).CurrentValue = utcNow;
                    }

                    break;

                case EntityState.Modified:
                    if (hasCreatedAt)
                    {
                        var createdAt = entry.Property(CreatedAtProperty);
                        createdAt.CurrentValue = createdAt.OriginalValue;
                        createdAt.IsModified = false;
                    }

                    if (hasUpdatedAt)
                    {
                        entry.Property(UpdatedAtProperty).CurrentValue = utcNow;
                    }

                    break;
            }
        }
    }
}
