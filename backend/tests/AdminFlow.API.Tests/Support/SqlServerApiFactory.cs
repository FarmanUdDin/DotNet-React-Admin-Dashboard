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
    private readonly string _databaseName = $"AdminFlowDb_Tests_{Guid.NewGuid():N}"[..30];

    protected override bool UseSqlite => false;

    protected override string ConnectionString =>
        SqlServerTestEnvironment.ConnectionStringFor(_databaseName)
        ?? throw new InvalidOperationException(SqlServerTestEnvironment.SkipReason);

    protected override void InitializeDatabase(ApplicationDbContext dbContext) => dbContext.Database.Migrate();

    protected override void Dispose(bool disposing)
    {
        if (disposing && SqlServerTestEnvironment.Server is not null)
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

/// <summary>Finds a reachable SQL Server once per test run.</summary>
public static class SqlServerTestEnvironment
{
    /// <summary>Override with the ADMINFLOW_TEST_SQLSERVER environment variable (server name only).</summary>
    private static readonly Lazy<string?> Probe = new(() =>
    {
        string?[] candidates = [Environment.GetEnvironmentVariable("ADMINFLOW_TEST_SQLSERVER"), @".\SQLEXPRESS", "."];

        foreach (var server in candidates.Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            try
            {
                using var connection = new SqlConnection(Build(server!, "master", connectTimeout: 3));
                connection.Open();
                return server;
            }
            catch (SqlException)
            {
                // Try the next candidate.
            }
        }

        return null;
    });

    public static string? Server => Probe.Value;

    public const string SkipReason =
        "No SQL Server instance is reachable (tried ADMINFLOW_TEST_SQLSERVER, .\\SQLEXPRESS and '.'). " +
        "SQL Server integration tests were skipped, not passed.";

    public static string? ConnectionStringFor(string database) =>
        Server is null ? null : Build(Server, database, connectTimeout: 15);

    private static string Build(string server, string database, int connectTimeout) =>
        new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            IntegratedSecurity = true,
            TrustServerCertificate = true,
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
