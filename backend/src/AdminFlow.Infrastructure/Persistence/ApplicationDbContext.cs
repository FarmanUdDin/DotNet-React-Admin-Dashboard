using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence;

/// <summary>
/// Primary EF Core database context for AdminFlow.
/// </summary>
/// <remarks>
/// Milestone 1 intentionally exposes no DbSets. ASP.NET Core Identity and the
/// custom user/role model are introduced in Milestone 2, at which point this
/// context will derive from IdentityDbContext.
/// </remarks>
public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly
        // (see the Configurations folder).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
