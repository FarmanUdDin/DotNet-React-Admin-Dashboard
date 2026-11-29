using AdminFlow.Application.Features.Authentication.Interfaces;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Dashboard;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Products;
using AdminFlow.Application.Features.Users;
using AdminFlow.Infrastructure.Business;
using AdminFlow.Infrastructure.Authentication;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure;

/// <summary>
/// Registers infrastructure services: persistence, ASP.NET Core Identity and seeding.
/// </summary>
public static class DependencyInjection
{
    private const string ConnectionStringName = "DefaultConnection";

    /// <summary>Health-check tag for checks that require the database (used by <c>/health/ready</c>).</summary>
    public const string DatabaseHealthCheckTag = "database";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' was not found. " +
                "Configure it in appsettings.Development.json, user secrets, or the " +
                $"'ConnectionStrings__{ConnectionStringName}' environment variable.");
        }

        services.TryAddSingleton(TimeProvider.System);

        // AddDbContext does not open a connection at startup, so the API can
        // start even when the database has not been created yet.
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sqlServer =>
            {
                sqlServer.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sqlServer.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null);
            }));

        services.AddAdminFlowIdentity();
        services.AddAdminFlowAuthentication(configuration);

        services.AddOptions<AdminSeedOptions>()
            .Bind(configuration.GetSection(AdminSeedOptions.SectionName));
        services.AddScoped<IdentitySeeder>();

        services.AddAdminFlowBusinessServices(configuration);

        services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>(
                name: "sql-server",
                tags: [DatabaseHealthCheckTag]);

        return services;
    }

    /// <summary>
    /// Token issuing, refresh-token persistence and the authentication use cases.
    /// The JWT bearer handler itself is configured by the API host.
    /// </summary>
    internal static IServiceCollection AddAdminFlowAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection(RefreshTokenOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<RegistrationOptions>()
            .Bind(configuration.GetSection(RegistrationOptions.SectionName));

        services.AddSingleton<JwtTokenService>();
        services.AddScoped<RefreshTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserSessionValidator, UserSessionValidator>();

        return services;
    }

    /// <summary>Catalog, customer, order, dashboard and user-management use cases.</summary>
    internal static IServiceCollection AddAdminFlowBusinessServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<OrderSettings>()
            .Bind(configuration.GetSection(OrderSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IUserManagementService, UserManagementService>();

        // Password setup tokens (administrator invitations) are valid for this long.
        var setupHours = configuration.GetValue("Users:PasswordSetupTokenLifetimeHours", 72);
        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromHours(Math.Clamp(setupHours, 1, 24 * 7)));

        return services;
    }

    /// <summary>
    /// Identity core services and EF Core stores. Uses <c>AddIdentityCore</c> rather than
    /// <c>AddIdentity</c> so no cookie authentication is registered: the API uses JWT
    /// bearer authentication. The default token providers (backed by ASP.NET Core Data
    /// Protection) issue the password setup tokens.
    /// </summary>
    internal static IdentityBuilder AddAdminFlowIdentity(this IServiceCollection services)
    {
        services.AddDataProtection();

        return services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredUniqueChars = 4;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();
    }
}
