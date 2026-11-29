using System.Data;
using System.Linq.Expressions;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Users;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Authentication;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Querying;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Identity;

/// <summary>
/// Administrative user and role management on top of ASP.NET Core Identity's <see cref="UserManager{TUser}"/>.
/// Changes that could remove administrative access run in a serializable transaction, so two
/// concurrent requests cannot both pass the "last active administrator" check.
/// </summary>
internal sealed partial class UserManagementService(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext dbContext,
    RefreshTokenService refreshTokenService,
    IOptions<DataProtectionTokenProviderOptions> tokenOptions,
    TimeProvider timeProvider,
    ILogger<UserManagementService> logger) : IUserManagementService
{
    private static readonly string AdminNormalized = RoleNames.Admin.ToUpperInvariant();

    private static readonly Dictionary<string, Expression<Func<UserRow, object?>>> SortKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["email"] = u => u.Email,
            ["firstName"] = u => u.FirstName,
            ["lastName"] = u => u.LastName,
            ["createdAt"] = u => u.CreatedAt
        };

    public async Task<PagedResult<UserDetailsResponse>> ListAsync(UserListQuery query, CancellationToken cancellationToken)
    {
        var users = dbContext.Users.AsNoTracking();

        if (query.SearchTerm is { } term)
        {
            var pattern = QueryExtensions.ContainsPattern(term);
            users = users.Where(u =>
                EF.Functions.Like(u.FirstName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(u.LastName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(u.Email!, pattern, QueryExtensions.LikeEscape));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role.Trim().ToUpperInvariant();
            users = users.Where(u => dbContext.UserRoles.Any(ur =>
                ur.UserId == u.Id && dbContext.Roles.Any(r => r.Id == ur.RoleId && r.NormalizedName == role)));
        }

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        var page = await Project(users)
            .OrderByKey(query.SortBy, query.IsDescending, SortKeys, "email", u => u.Id)
            .ToPagedResultAsync(query, cancellationToken);

        var now = timeProvider.GetUtcNow();
        return new PagedResult<UserDetailsResponse>(
            [.. page.Items.Select(u => u.ToResponse(now))], page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<Result<UserDetailsResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await Project(dbContext.Users.AsNoTracking().Where(u => u.Id == id))
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? UserErrors.NotFound : row.ToResponse(timeProvider.GetUtcNow());
    }

    /// <summary>
    /// Creates an account <b>without a password</b> and returns a single-use password setup token.
    /// The administrator never sees or chooses the user's password, and the account cannot sign
    /// in until the user completes setup.
    /// </summary>
    public async Task<Result<CreatedUserResponse>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return UserErrors.DuplicateEmail;
        }

        var roles = await ResolveRolesAsync(request.Roles.Count == 0 ? [RoleNames.Staff] : request.Roles, cancellationToken);
        if (!roles.IsSuccess)
        {
            return roles.Error;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            IsActive = true
        };

        var strategy = dbContext.Database.CreateExecutionStrategy();
        var created = await strategy.ExecuteAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

            var result = await userManager.CreateAsync(user);
            if (!result.Succeeded)
            {
                return result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                    ? UserErrors.DuplicateEmail
                    : CommonErrors.Validation("Email", string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            EnsureSucceeded(await userManager.AddToRolesAsync(user, roles.Value), "assign roles");
            await transaction.CommitAsync(ct);
            return Result.Success();
        }, cancellationToken);

        if (!created.IsSuccess)
        {
            return created.Error;
        }

        LogUserCreated(user.Id, string.Join(",", roles.Value));

        var setup = await CreateSetupTokenAsync(user);
        var details = await GetAsync(user.Id, cancellationToken);

        return new CreatedUserResponse(details.Value, setup);
    }

    public async Task<Result<UserDetailsResponse>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return UserErrors.NotFound;
        }

        var email = request.Email.Trim();
        var emailChanged = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);

        if (emailChanged && await userManager.FindByEmailAsync(email) is { } other && other.Id != id)
        {
            return UserErrors.DuplicateEmail;
        }

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.Email = email;
        user.UserName = email;

        // A new email changes the identity in issued tokens, so outstanding access tokens are invalidated.
        var result = emailChanged ? await userManager.UpdateSecurityStampAsync(user) : await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                ? UserErrors.DuplicateEmail
                : CommonErrors.Validation("Email", string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// Activates or deactivates a user. Deactivation ends every session immediately (refresh
    /// tokens are revoked, and access tokens fail the per-request check). Administrators cannot
    /// deactivate themselves, and the last active administrator cannot be deactivated.
    /// </summary>
    public async Task<Result<UserDetailsResponse>> SetStatusAsync(
        Guid id,
        UpdateStatusRequest request,
        Guid actingUserId,
        CancellationToken cancellationToken)
    {
        var activate = request.IsActive == true;
        if (!activate && id == actingUserId)
        {
            return UserErrors.SelfLockout;
        }

        var outcome = await InSerializableTransactionAsync(async ct =>
        {
            var user = await userManager.FindByIdAsync(id.ToString());
            if (user is null)
            {
                return UserErrors.NotFound;
            }

            if (user.IsActive == activate)
            {
                return Result.Success();
            }

            if (!activate
                && await userManager.IsInRoleAsync(user, RoleNames.Admin)
                && await CountOtherActiveAdministratorsAsync(id, ct) == 0)
            {
                return UserErrors.LastActiveAdministrator;
            }

            user.IsActive = activate;
            if (activate)
            {
                EnsureSucceeded(await userManager.UpdateAsync(user), "activate the user");
            }
            else
            {
                EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user), "deactivate the user");
                await refreshTokenService.RevokeAllForUserAsync(id, RefreshTokenRevocationReason.UserInactive, null, ct);
            }

            LogStatusChanged(id, activate, actingUserId);
            return Result.Success();
        }, cancellationToken);

        return outcome.IsSuccess ? await GetAsync(id, cancellationToken) : outcome.Error;
    }

    /// <summary>
    /// Replaces the user's roles with the requested set. Removing the Admin role from yourself or
    /// from the last active administrator is rejected. The security stamp is rotated, so access
    /// tokens with the old roles stop working at once and the next refresh carries the new roles.
    /// </summary>
    public async Task<Result<UserDetailsResponse>> SetRolesAsync(
        Guid id,
        UpdateUserRolesRequest request,
        Guid actingUserId,
        CancellationToken cancellationToken)
    {
        var roles = await ResolveRolesAsync(request.Roles, cancellationToken);
        if (!roles.IsSuccess)
        {
            return roles.Error;
        }

        var outcome = await InSerializableTransactionAsync(async ct =>
        {
            var user = await userManager.FindByIdAsync(id.ToString());
            if (user is null)
            {
                return UserErrors.NotFound;
            }

            var current = await userManager.GetRolesAsync(user);
            var removingAdmin = current.Contains(RoleNames.Admin) && !roles.Value.Contains(RoleNames.Admin);

            if (removingAdmin && id == actingUserId)
            {
                return UserErrors.SelfLockout;
            }

            if (removingAdmin && user.IsActive && await CountOtherActiveAdministratorsAsync(id, ct) == 0)
            {
                return UserErrors.LastActiveAdministrator;
            }

            var toRemove = current.Except(roles.Value, StringComparer.Ordinal).ToList();
            var toAdd = roles.Value.Except(current, StringComparer.Ordinal).ToList();

            if (toRemove.Count > 0)
            {
                EnsureSucceeded(await userManager.RemoveFromRolesAsync(user, toRemove), "remove roles");
            }

            if (toAdd.Count > 0)
            {
                EnsureSucceeded(await userManager.AddToRolesAsync(user, toAdd), "add roles");
            }

            if (toAdd.Count > 0 || toRemove.Count > 0)
            {
                EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user), "rotate the security stamp");
                LogRolesChanged(id, string.Join(",", roles.Value), actingUserId);
            }

            return Result.Success();
        }, cancellationToken);

        return outcome.IsSuccess ? await GetAsync(id, cancellationToken) : outcome.Error;
    }

    public async Task<Result<PasswordSetupResponse>> CreatePasswordSetupAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return UserErrors.NotFound;
        }

        if (!user.IsActive)
        {
            return UserErrors.UserInactive;
        }

        return await CreateSetupTokenAsync(user);
    }

    public async Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken) =>
        await dbContext.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleResponse(r.Id, r.Name!, r.Description, dbContext.UserRoles.Count(ur => ur.RoleId == r.Id)))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// A data-protected, security-stamp-bound token from Identity's default token provider.
    /// It stops working once the password is set, because setting it rotates the stamp.
    /// </summary>
    private async Task<PasswordSetupResponse> CreateSetupTokenAsync(ApplicationUser user)
    {
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var expires = timeProvider.GetUtcNow().UtcDateTime.Add(tokenOptions.Value.TokenLifespan);

        return new PasswordSetupResponse(user.Id, user.Email ?? string.Empty, token, expires);
    }

    private async Task<Result<IReadOnlyList<string>>> ResolveRolesAsync(
        IEnumerable<string> requested,
        CancellationToken cancellationToken)
    {
        var normalized = requested
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        var known = await dbContext.Roles.AsNoTracking()
            .Where(r => normalized.Contains(r.NormalizedName!))
            .Select(r => new { r.Name, r.NormalizedName })
            .ToListAsync(cancellationToken);

        var unknown = normalized.Except(known.Select(k => k.NormalizedName!)).ToList();
        if (unknown.Count > 0 || known.Count == 0)
        {
            return UserErrors.UnknownRoles(unknown.Count > 0 ? unknown : ["(none)"]);
        }

        // Canonical names from the database, never the client's spelling.
        return known.Select(k => k.Name!).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    private Task<int> CountOtherActiveAdministratorsAsync(Guid excludeUserId, CancellationToken cancellationToken) =>
        (from userRole in dbContext.UserRoles
         join role in dbContext.Roles on userRole.RoleId equals role.Id
         join user in dbContext.Users on userRole.UserId equals user.Id
         where role.NormalizedName == AdminNormalized && user.IsActive && user.Id != excludeUserId
         select user.Id).CountAsync(cancellationToken);

    private Task<Result> InSerializableTransactionAsync(
        Func<CancellationToken, Task<Result>> operation,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        // A deadlock between two serializable transactions is a transient error that the retrying
        // strategy re-runs, so the loser re-evaluates the administrator count.
        return strategy.ExecuteAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var result = await operation(ct);
            if (result.IsSuccess)
            {
                await transaction.CommitAsync(ct);
            }

            return result;
        }, cancellationToken);
    }

    private IQueryable<UserRow> Project(IQueryable<ApplicationUser> users) =>
        users.Select(u => new UserRow
        {
            Id = u.Id,
            FirstName = u.FirstName,
            LastName = u.LastName,
            Email = u.Email ?? string.Empty,
            IsActive = u.IsActive,
            LockoutEnd = u.LockoutEnd,
            Roles = (from ur in dbContext.UserRoles
                     join r in dbContext.Roles on ur.RoleId equals r.Id
                     where ur.UserId == u.Id
                     orderby r.Name
                     select r.Name!).ToList(),
            CreatedAt = u.CreatedAt,
            UpdatedAt = u.UpdatedAt
        });

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity failed to {operation}: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }
    }

    [LoggerMessage(EventId = 6001, Level = LogLevel.Information, Message = "User {UserId} created with roles {Roles}.")]
    private partial void LogUserCreated(Guid userId, string roles);

    [LoggerMessage(EventId = 6002, Level = LogLevel.Information, Message = "User {UserId} active = {IsActive} (changed by {ActingUserId}).")]
    private partial void LogStatusChanged(Guid userId, bool isActive, Guid actingUserId);

    [LoggerMessage(EventId = 6003, Level = LogLevel.Information, Message = "User {UserId} roles set to {Roles} (changed by {ActingUserId}).")]
    private partial void LogRolesChanged(Guid userId, string roles, Guid actingUserId);

    /// <summary>Projection target; <c>IsLockedOut</c> is computed after the query because SQLite cannot compare DateTimeOffset.</summary>
    private sealed class UserRow
    {
        public Guid Id { get; init; }
        public string FirstName { get; init; } = string.Empty;
        public string LastName { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public bool IsActive { get; init; }
        public DateTimeOffset? LockoutEnd { get; init; }
        public List<string> Roles { get; init; } = [];
        public DateTime CreatedAt { get; init; }
        public DateTime UpdatedAt { get; init; }

        public UserDetailsResponse ToResponse(DateTimeOffset now) =>
            new(Id, FirstName, LastName, Email, IsActive, LockoutEnd > now, Roles, CreatedAt, UpdatedAt);
    }
}
