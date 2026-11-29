using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Seed;
using AdminFlow.Infrastructure.Tests.Support;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AdminFlow.Infrastructure.Tests.Seed;

public sealed class IdentitySeederTests : IDisposable
{
    // Test-only value that satisfies the configured password policy.
    private const string ValidPassword = "Seed-Test-Pa55word!";
    private const string AdminEmail = "admin@adminflow.test";

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private ServiceProvider BuildServices(Action<AdminSeedOptions> configure)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<TimeProvider>(_database.Clock);
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_database.Connection));
        services.AddAdminFlowIdentity();
        services.Configure(configure);
        services.AddScoped<IdentitySeeder>();

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task<IdentitySeedResult> SeedAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync();
    }

    [Fact]
    public async Task Seeding_is_idempotent()
    {
        await using var provider = BuildServices(o =>
        {
            o.Email = AdminEmail;
            o.Password = ValidPassword;
        });

        var first = await SeedAsync(provider);
        var second = await SeedAsync(provider);

        Assert.Equal(3, first.RolesCreated);
        Assert.Equal(AdminSeedOutcome.Created, first.Administrator);
        Assert.Equal(0, second.RolesCreated);
        Assert.Equal(AdminSeedOutcome.AlreadyExists, second.Administrator);

        await using var context = _database.CreateContext();
        Assert.Equal(
            [RoleNames.Admin, RoleNames.Manager, RoleNames.Staff],
            await context.Roles.Select(r => r.Name!).OrderBy(n => n).ToListAsync());
        Assert.Equal(1, await context.Users.CountAsync());
        Assert.Equal(1, await context.UserRoles.CountAsync());
    }

    [Fact]
    public async Task Administrator_gets_only_the_admin_role_and_a_hashed_password()
    {
        await using var provider = BuildServices(o =>
        {
            o.Email = AdminEmail;
            o.Password = ValidPassword;
        });

        await SeedAsync(provider);

        await using var scope = provider.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(AdminEmail);

        Assert.NotNull(admin);
        Assert.Equal([RoleNames.Admin], await userManager.GetRolesAsync(admin));
        Assert.NotEqual(ValidPassword, admin.PasswordHash);
        Assert.True(await userManager.CheckPasswordAsync(admin, ValidPassword));
        Assert.True(admin.IsActive);
        Assert.True(admin.LockoutEnabled);
    }

    [Fact]
    public async Task Missing_admin_configuration_seeds_roles_but_no_user()
    {
        await using var provider = BuildServices(o => o.Email = AdminEmail);

        var result = await SeedAsync(provider);

        Assert.Equal(3, result.RolesCreated);
        Assert.Equal(AdminSeedOutcome.NotConfigured, result.Administrator);

        await using var context = _database.CreateContext();
        Assert.Equal(0, await context.Users.CountAsync());
    }

    [Theory]
    [InlineData("short1!")]
    [InlineData("alllowercase1!")]
    [InlineData("NoDigitsHere!")]
    [InlineData("NoSymbols123")]
    public async Task Weak_admin_password_fails_without_creating_a_user(string weakPassword)
    {
        await using var provider = BuildServices(o =>
        {
            o.Email = AdminEmail;
            o.Password = weakPassword;
        });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(provider));

        Assert.DoesNotContain(weakPassword, exception.Message, StringComparison.Ordinal);

        await using var context = _database.CreateContext();
        Assert.Equal(0, await context.Users.CountAsync());
    }

    [Fact]
    public async Task Existing_administrator_without_the_role_gets_it_without_password_reset()
    {
        await using (var setupProvider = BuildServices(_ => { }))
        {
            await SeedAsync(setupProvider);

            await using var scope = setupProvider.CreateAsyncScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var result = await userManager.CreateAsync(
                new ApplicationUser { UserName = AdminEmail, Email = AdminEmail, FirstName = "Existing", LastName = "Admin" },
                ValidPassword);
            Assert.True(result.Succeeded);
        }

        await using var provider = BuildServices(o =>
        {
            o.Email = AdminEmail;
            o.Password = "Another-Pa55word!";
        });

        var outcome = await SeedAsync(provider);
        Assert.Equal(AdminSeedOutcome.RoleAssigned, outcome.Administrator);

        await using var verifyScope = provider.CreateAsyncScope();
        var manager = verifyScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = (await manager.FindByEmailAsync(AdminEmail))!;
        Assert.True(await manager.IsInRoleAsync(admin, RoleNames.Admin));
        Assert.True(await manager.CheckPasswordAsync(admin, ValidPassword));
    }
}
