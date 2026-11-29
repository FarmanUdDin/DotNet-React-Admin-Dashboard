using System.ComponentModel.DataAnnotations;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Authentication;

namespace AdminFlow.Application.Features.Users;

/// <summary><c>GET /api/v1/users</c>: search by name or email, filter by role and <c>isActive</c>.</summary>
public sealed record UserListQuery : PagedQuery
{
    [AllowedSortFields("email", "firstName", "lastName", "createdAt")]
    public string? SortBy { get; init; }

    [StringLength(256)]
    public string? Role { get; init; }

    public bool? IsActive { get; init; }
}

/// <summary>Administrative view of a user. Never contains password hashes, security stamps or tokens.</summary>
public sealed record UserDetailsResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    bool IsActive,
    bool IsLockedOut,
    IReadOnlyList<string> Roles,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record CreateUserRequest
{
    [Required]
    [StringLength(AuthValidation.NameMaxLength, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.NameMaxLength, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(AuthValidation.EmailMaxLength)]
    public string Email { get; init; } = string.Empty;

    /// <summary>Role names. Defaults to Staff when empty.</summary>
    [MaxLength(10)]
    public IReadOnlyList<string> Roles { get; init; } = [];
}

public sealed record UpdateUserRequest
{
    [Required]
    [StringLength(AuthValidation.NameMaxLength, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.NameMaxLength, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(AuthValidation.EmailMaxLength)]
    public string Email { get; init; } = string.Empty;
}

public sealed record UpdateUserRolesRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "A user needs at least one role. Deactivate the user to remove all access.")]
    [MaxLength(10)]
    public IReadOnlyList<string> Roles { get; init; } = [];
}

/// <summary>
/// A single-use password setup token. The administrator delivers it to the user out of band
/// (an invitation link). The user then sets their own password with
/// <c>POST /api/v1/auth/setup-password</c>. No password is ever generated for or shown to anyone.
/// </summary>
public sealed record PasswordSetupResponse(Guid UserId, string Email, string Token, DateTime ExpiresAtUtc);

public sealed record CreatedUserResponse(UserDetailsResponse User, PasswordSetupResponse PasswordSetup);

public sealed record RoleResponse(Guid Id, string Name, string? Description, int UserCount);

/// <summary>
/// Administrative user management. <paramref name="actingUserId"/> is always the authenticated caller
/// (from the access token) and is used to prevent self-lockout.
/// </summary>
public interface IUserManagementService
{
    Task<PagedResult<UserDetailsResponse>> ListAsync(UserListQuery query, CancellationToken cancellationToken);

    Task<Result<UserDetailsResponse>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<CreatedUserResponse>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken);

    Task<Result<UserDetailsResponse>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken);

    Task<Result<UserDetailsResponse>> SetStatusAsync(
        Guid id, UpdateStatusRequest request, Guid actingUserId, CancellationToken cancellationToken);

    Task<Result<UserDetailsResponse>> SetRolesAsync(
        Guid id, UpdateUserRolesRequest request, Guid actingUserId, CancellationToken cancellationToken);

    Task<Result<PasswordSetupResponse>> CreatePasswordSetupAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken);
}

public static class UserErrors
{
    public static readonly Error NotFound = CommonErrors.NotFound("User");

    public static readonly Error DuplicateEmail = new(
        "user.duplicate_email", "An account with this email address already exists.", ErrorType.Conflict);

    public static Error UnknownRoles(IEnumerable<string> roles) => CommonErrors.Validation(
        "Roles", $"Unknown roles: {string.Join(", ", roles)}.");

    public static readonly Error LastActiveAdministrator = new(
        "user.last_active_admin",
        "This change would leave the system without an active administrator.",
        ErrorType.Conflict);

    public static readonly Error SelfLockout = new(
        "user.self_lockout",
        "You cannot deactivate your own account or remove your own Admin role.",
        ErrorType.Conflict);

    public static readonly Error UserInactive = new(
        "user.inactive", "Activate the user before creating a password setup token.", ErrorType.Conflict);
}
