using AdminFlow.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Tests.Support;

/// <summary>
/// Hosts the API against a <b>real SQL Server</b> using a throwaway database
/// (<c>AdminFlowDb_Tests_&lt;random&gt;</c>), created by applying the real EF Core migrations and
/// dropped on dispose. The developer database <c>AdminFlowDb</c> is never touched.
/// </summary>
public class SqlServerApiFactory : AdminFlowApiFactory
{
    private readonly string _databaseName = $"{SqlServerTestEnvironment.TestDatabasePrefix}{Guid.NewGuid():N}"[..30];

    protected override bool UseSqlite => false;

    protected override string ConnectionString =>
        SqlServerTestEnvironment.ConnectionStringFor(_databaseName)
        ?? throw new InvalidOperationException(SqlServerTestEnvironment.SkipReason);

    protected override void InitializeDatabase(ApplicationDbContext dbContext) => dbContext.Database.Migrate();

    protected override void Dispose(bool disposing)
    {
        // Only the database this factory created (test prefix + random suffix) is ever dropped.
        if (disposing && SqlServerTestEnvironment.Server is not null
            && _databaseName.StartsWith(SqlServerTestEnvironment.TestDatabasePrefix, StringComparison.Ordinal))
        {
            try
            {
                using var connection = new SqlConnection(SqlServerTestEnvironment.ConnectionStringFor("master"));
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText =
                    $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN " +
                    $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                    $"DROP DATABASE [{_databaseName}]; END";
                command.ExecuteNonQuery();
            }
            catch (SqlException)
            {
                // Best effort: a leftover test database is harmless and clearly named.
            }
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// Finds a reachable SQL Server once per test run.
/// <list type="bullet">
///   <item><c>ADMINFLOW_TEST_CONNECTION_STRING</c>: a full connection string (server, authentication,
///   encryption). Its database name is <b>ignored</b>: every factory always creates and drops its own
///   <c>AdminFlowDb_Tests_&lt;random&gt;</c> database, so tests can never touch an existing database.</item>
///   <item><c>ADMINFLOW_TEST_SQLSERVER</c>: a server name only, with Windows authentication.</item>
///   <item>Otherwise <c>.\SQLEXPRESS</c>, then the default instance <c>.</c>.</item>
/// </list>
/// </summary>
public static class SqlServerTestEnvironment
{
    public const string ConnectionStringVariable = "ADMINFLOW_TEST_CONNECTION_STRING";
    public const string ServerVariable = "ADMINFLOW_TEST_SQLSERVER";

    /// <summary>Prefix of every database the tests create; only such databases are ever dropped.</summary>
    public const string TestDatabasePrefix = "AdminFlowDb_Tests_";

    private static readonly Lazy<SqlConnectionStringBuilder?> Probe = new(() =>
    {
        foreach (var candidate in Candidates())
        {
            try
            {
                using var connection = new SqlConnection(WithDatabase(candidate, "master", connectTimeout: 3));
                connection.Open();
                return candidate;
            }
            catch (SqlException)
            {
                // Try the next candidate.
            }
        }

        return null;
    });

    public static string? Server => Probe.Value?.DataSource;

    public const string SkipReason =
        "No SQL Server instance is reachable (tried ADMINFLOW_TEST_CONNECTION_STRING, ADMINFLOW_TEST_SQLSERVER, " +
        ".\\SQLEXPRESS and '.'). SQL Server integration tests were skipped, not passed.";

    /// <summary>A connection string for <paramref name="database"/>: <c>master</c> or a test-owned database.</summary>
    public static string? ConnectionStringFor(string database)
    {
        if (database != "master" && !database.StartsWith(TestDatabasePrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refusing to connect tests to '{database}': not a test-owned database.");
        }

        return Probe.Value is null ? null : WithDatabase(Probe.Value, database, connectTimeout: 15);
    }

    private static IEnumerable<SqlConnectionStringBuilder> Candidates()
    {
        var full = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (!string.IsNullOrWhiteSpace(full))
        {
            yield return new SqlConnectionStringBuilder(full);
        }

        string?[] servers = [Environment.GetEnvironmentVariable(ServerVariable), @".\SQLEXPRESS", "."];
        foreach (var server in servers.Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            yield return new SqlConnectionStringBuilder
            {
                DataSource = server,
                IntegratedSecurity = true,
                TrustServerCertificate = true
            };
        }
    }

    private static string WithDatabase(SqlConnectionStringBuilder template, string database, int connectTimeout) =>
        new SqlConnectionStringBuilder(template.ConnectionString)
        {
            InitialCatalog = database,
            MultipleActiveResultSets = true,
            ConnectTimeout = connectTimeout
        }.ConnectionString;
}

/// <summary>A fact that runs only when SQL Server is available; otherwise it is reported as skipped.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (SqlServerTestEnvironment.Server is null)
        {
            Skip = SqlServerTestEnvironment.SkipReason;
        }
    }
}
