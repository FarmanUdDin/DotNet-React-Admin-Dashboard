using System.Security.Cryptography;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AdminFlow.API.Tests.Support;

/// <summary>
/// Hosts the real API pipeline (JWT, authorization, CSRF, rate limiting, ProblemDetails) with
/// SQL Server replaced by SQLite in memory, a controllable clock, and test-only secrets.
/// </summary>
public class AdminFlowApiFactory : WebApplicationFactory<Program>
{
    public const string Issuer = "AdminFlow.API.Tests";
    public const string Audience = "AdminFlow.Tests.Client";
    public const string FrontendOrigin = "http://localhost:5173";
    public const string AdminEmail = "admin@adminflow.test";

    /// <summary>Test-only credential that satisfies the password policy.</summary>
    public const string DefaultPassword = "Test-Pa55word!";

    private SqliteConnection? _connection;

    /// <summary>The connection string Program.cs sees. SQL Server factories override this.</summary>
    protected virtual string ConnectionString => "DataSource=replaced-by-tests";

    /// <summary>SQLite in memory by default; <see cref="SqlServerApiFactory"/> uses the real provider.</summary>
    protected virtual bool UseSqlite => true;

    /// <summary>Random per test run; never a real secret.</summary>
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public TestClock Clock { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>Settings a derived factory can override (for example, rate limits).</summary>
    protected virtual IDictionary<string, string?> Settings => new Dictionary<string, string?>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = ConnectionString,
            ["Jwt:Issuer"] = Issuer,
            ["Jwt:Audience"] = Audience,
            ["Jwt:SigningKey"] = SigningKey,
            ["Jwt:AccessTokenExpirationMinutes"] = "15",
            ["Registration:Enabled"] = "true",
            ["Cors:AllowedOrigins:0"] = FrontendOrigin,
            ["AdminSeed:Email"] = AdminEmail,
            ["AdminSeed:Password"] = DefaultPassword,
            ["RateLimiting:Login:PermitLimit"] = "1000",
            ["RateLimiting:Register:PermitLimit"] = "1000",
            ["RateLimiting:Refresh:PermitLimit"] = "1000"
        };

        foreach (var (key, value) in Settings)
        {
            settings[key] = value;
        }

        // UseSetting values are visible to Program.cs while services are registered.
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            if (UseSqlite)
            {
                _connection = new SqliteConnection("DataSource=:memory:");
                _connection.Open();

                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>(options => options
                    .UseSqlite(_connection)
                    .ReplaceService<IModelCustomizer, SqliteDecimalModelCustomizer>());
            }

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            // Business timestamps follow the test clock; JWT lifetimes are always checked against real time.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.TimeProvider = TimeProvider.System);

            // Test-only endpoints protected by each authorization policy.
            services.AddControllers().AddApplicationPart(typeof(AdminFlowApiFactory).Assembly);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        InitializeDatabase(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync().GetAwaiter().GetResult();

        return host;
    }

    /// <summary>Creates the schema. SQLite uses EnsureCreated; SQL Server applies the real migrations.</summary>
    protected virtual void InitializeDatabase(ApplicationDbContext dbContext) => dbContext.Database.EnsureCreated();

    /// <summary>An HTTPS client that does not store cookies, so tests control them explicitly.</summary>
    public HttpClient CreateApiClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false
        });

    public async Task<TestUser> CreateUserAsync(string role, bool isActive = true)
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@adminflow.test";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = role,
            LastName = "User",
            IsActive = isActive
        };

        EnsureSucceeded(await userManager.CreateAsync(user, DefaultPassword));
        EnsureSucceeded(await userManager.AddToRoleAsync(user, role));

        return new TestUser(user.Id, email, DefaultPassword);
    }

    public async Task SetActiveAsync(Guid userId, bool isActive)
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        user!.IsActive = isActive;
        EnsureSucceeded(await userManager.UpdateAsync(user));
    }

    public async Task<T> QueryDbAsync<T>(Func<ApplicationDbContext, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection?.Dispose();
        }
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}

public sealed record TestUser(Guid Id, string Email, string Password);

/// <summary>A clock tests can move forward, for example to expire refresh tokens.</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private long _ticks = start.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

    /// <summary>
    /// Moves the clock to a fixed instant, for example to place orders on given days. Get access
    /// tokens before calling this: JWT lifetimes are validated against the real clock.
    /// </summary>
    public void Set(DateTimeOffset instant) => Interlocked.Exchange(ref _ticks, instant.UtcTicks);
}

/// <summary>
/// SQLite (test provider only) cannot ORDER BY or SUM <c>decimal</c> columns, which it stores as
/// TEXT. For tests, decimals are stored as REAL and rounded back to 2 decimal places. Production
/// SQL Server keeps <c>decimal(18,2)</c>; that mapping is verified separately.
/// </summary>
public sealed class SqliteDecimalModelCustomizer(ModelCustomizerDependencies dependencies) : ModelCustomizer(dependencies)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        foreach (var property in modelBuilder.Model.GetEntityTypes()
                     .SelectMany(e => e.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal)))
        {
            property.SetValueConverter(new ValueConverter<decimal, double>(
                value => (double)value,
                value => Math.Round((decimal)value, 2)));
        }
    }
}
