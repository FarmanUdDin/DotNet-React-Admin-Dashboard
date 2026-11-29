using AdminFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Persistence.Seed;

/// <summary>
/// Idempotently seeds the built-in roles and the configured initial administrator.
/// Safe to run repeatedly: existing roles and users are left untouched.
/// </summary>
public sealed partial class IdentitySeeder(
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IOptions<AdminSeedOptions> adminOptions,
    ILogger<IdentitySeeder> logger)
{
    private static readonly (string Name, string Description)[] Roles =
    [
        (RoleNames.Admin, "Full system access."),
        (RoleNames.Manager, "Manages products, customers, orders and reports."),
        (RoleNames.Staff, "Views the dashboard and customers and performs permitted order operations.")
    ];

    public async Task<IdentitySeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        var rolesCreated = await SeedRolesAsync(cancellationToken);
        var adminOutcome = await SeedAdministratorAsync(cancellationToken);

        return new IdentitySeedResult(rolesCreated, adminOutcome);
    }

    private async Task<int> SeedRolesAsync(CancellationToken cancellationToken)
    {
        var created = 0;

        foreach (var (name, description) in Roles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await roleManager.RoleExistsAsync(name))
            {
                continue;
            }

            EnsureSucceeded(
                await roleManager.CreateAsync(new ApplicationRole(name, description)),
                $"create role '{name}'");

            LogRoleCreated(name);
            created++;
        }

        return created;
    }

    private async Task<AdminSeedOutcome> SeedAdministratorAsync(CancellationToken cancellationToken)
    {
        var options = adminOptions.Value;

        if (!options.IsConfigured)
        {
            LogAdminNotConfigured(AdminSeedOptions.SectionName);
            return AdminSeedOutcome.NotConfigured;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var email = options.Email!.Trim();
        var existing = await userManager.FindByEmailAsync(email);

        if (existing is not null)
        {
            // Never reset an existing administrator's password; only make sure the role is assigned.
            if (!await userManager.IsInRoleAsync(existing, RoleNames.Admin))
            {
                EnsureSucceeded(
                    await userManager.AddToRoleAsync(existing, RoleNames.Admin),
                    "assign the Admin role to the configured administrator");

                LogAdminRoleAssigned(email);
                return AdminSeedOutcome.RoleAssigned;
            }

            LogAdminAlreadyExists(email);
            return AdminSeedOutcome.AlreadyExists;
        }

        var admin = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = options.FirstName.Trim(),
            LastName = options.LastName.Trim(),
            IsActive = true
        };

        // Validate before creating so a weak password fails fast with Identity's own
        // error messages. CreateAsync hashes the password with the built-in PasswordHasher.
        foreach (var validator in userManager.PasswordValidators)
        {
            EnsureSucceeded(
                await validator.ValidateAsync(userManager, admin, options.Password!),
                "validate the configured administrator password");
        }

        EnsureSucceeded(await userManager.CreateAsync(admin, options.Password!), "create the administrator");
        EnsureSucceeded(await userManager.AddToRoleAsync(admin, RoleNames.Admin), "assign the Admin role");

        LogAdminCreated(email);
        return AdminSeedOutcome.Created;
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (result.Succeeded)
        {
            return;
        }

        // Identity error descriptions never contain the password itself.
        var errors = string.Join(" ", result.Errors.Select(e => e.Description));
        throw new InvalidOperationException($"Identity seeding failed to {operation}: {errors}");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created role {RoleName}.")]
    private partial void LogRoleCreated(string roleName);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Initial administrator was not seeded: '{Section}:Email' and '{Section}:Password' are not configured. " +
                  "Set them with user secrets or environment variables.")]
    private partial void LogAdminNotConfigured(string section);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created initial administrator {Email}.")]
    private partial void LogAdminCreated(string email);

    [LoggerMessage(Level = LogLevel.Information, Message = "Assigned the Admin role to existing user {Email}.")]
    private partial void LogAdminRoleAssigned(string email);

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial administrator {Email} already exists; nothing changed.")]
    private partial void LogAdminAlreadyExists(string email);
}

/// <summary>Outcome of the administrator part of <see cref="IdentitySeeder.SeedAsync"/>.</summary>
public enum AdminSeedOutcome
{
    NotConfigured,
    Created,
    RoleAssigned,
    AlreadyExists
}

/// <summary>Summary of an identity seeding run.</summary>
public sealed record IdentitySeedResult(int RolesCreated, AdminSeedOutcome Administrator);
