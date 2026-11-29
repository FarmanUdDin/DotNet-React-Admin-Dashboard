using AdminFlow.Infrastructure;
using AdminFlow.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace AdminFlow.API.Extensions;

/// <summary>
/// Endpoint mapping and one-off maintenance commands for the API host.
/// </summary>
internal static class WebApplicationExtensions
{
    /// <summary>Command-line switch that runs identity seeding and exits.</summary>
    public const string SeedCommand = "--seed";

    /// <summary>
    /// <c>/health</c>: liveness, never touches the database.
    /// <c>/health/ready</c>: readiness, includes the SQL Server connectivity check.
    /// </summary>
    public static WebApplication MapAdminFlowHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = check => !check.Tags.Contains(DependencyInjection.DatabaseHealthCheckTag)
        }).AllowAnonymous();

        app.MapHealthChecks("/health/ready").AllowAnonymous();

        return app;
    }

    public static bool IsSeedCommand(string[] args) =>
        args.Contains(SeedCommand, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Seeds roles and the configured administrator, then returns a process exit code.
    /// Run explicitly with <c>dotnet run --project src/AdminFlow.API -- --seed</c>
    /// after the database has been migrated.
    /// </summary>
    public static async Task<int> RunIdentitySeedAsync(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AdminFlow.Seed");

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var seeder = scope.ServiceProvider.GetRequiredService<IdentitySeeder>();

            var result = await seeder.SeedAsync(app.Lifetime.ApplicationStopping);

            logger.LogInformation(
                "Identity seeding completed. Roles created: {RolesCreated}. Administrator: {Administrator}.",
                result.RolesCreated,
                result.Administrator);

            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Identity seeding failed.");
            return 1;
        }
    }
}
