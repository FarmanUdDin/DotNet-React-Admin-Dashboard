using AdminFlow.API.Authorization;
using AdminFlow.API.Common;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>User administration. Admin only.</summary>
[ApiController]
[Route("api/v1/users")]
[Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController(IUserManagementService users) : ControllerBase
{
    /// <summary>
    /// Lists users. Search: first name, last name, email. Filters: role, isActive.
    /// Sort: email (default), firstName, lastName, createdAt.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<UserDetailsResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] UserListQuery query, CancellationToken cancellationToken) =>
        Ok(await users.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await users.GetAsync(id, cancellationToken));

    /// <summary>
    /// Creates an account without a password and returns a single-use password setup token
    /// (valid 72 hours by default). Deliver it to the user, who calls <c>POST /api/v1/auth/setup-password</c>.
    /// Roles default to Staff.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreatedUserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken cancellationToken) =>
        this.CreatedOrProblem(await users.CreateAsync(request, cancellationToken), nameof(Get), u => u.User.Id);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<UserDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, UpdateUserRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await users.UpdateAsync(id, request, cancellationToken));

    /// <summary>Activates or deactivates a user. You cannot deactivate yourself or the last active administrator.</summary>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<UserDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetStatus(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await users.SetStatusAsync(id, request, User.GetUserId(), cancellationToken));

    /// <summary>Replaces the user's roles. You cannot remove your own Admin role or the last active administrator's.</summary>
    [HttpPut("{id:guid}/roles")]
    [ProducesResponseType<UserDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetRoles(Guid id, UpdateUserRolesRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await users.SetRolesAsync(id, request, User.GetUserId(), cancellationToken));

    /// <summary>Issues a new password setup token (for example, when the previous invitation expired).</summary>
    [HttpPost("{id:guid}/password-setup")]
    [ProducesResponseType<PasswordSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreatePasswordSetup(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await users.CreatePasswordSetupAsync(id, cancellationToken));
}

/// <summary>Roles and their member counts. Admin only.</summary>
[ApiController]
[Route("api/v1/roles")]
[Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
public sealed class RolesController(IUserManagementService users) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RoleResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await users.ListRolesAsync(cancellationToken));
}
