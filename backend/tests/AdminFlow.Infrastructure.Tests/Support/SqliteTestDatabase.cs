using AdminFlow.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Tests.Support;

/// <summary>
/// An in-memory SQLite database with the AdminFlow schema. Unlike the EF Core InMemory
/// provider, SQLite enforces unique indexes, foreign keys, NOT NULL and CHECK constraints.
/// The database lives as long as the open connection, i.e. for one test.
/// </summary>
internal sealed class SqliteTestDatabase : IDisposable
{
    public SqliteTestDatabase()
    {
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public SqliteConnection Connection { get; }

    public TestTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero));

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(Connection)
            .Options;

        return new ApplicationDbContext(options, Clock);
    }

    public void Dispose() => Connection.Dispose();
}

/// <summary>A controllable clock for deterministic audit timestamps.</summary>
internal sealed class TestTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}
