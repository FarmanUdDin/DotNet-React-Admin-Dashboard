using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Authentication;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Application.Features.Authentication.Interfaces;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>
/// ASP.NET Core Identity–based implementation of the authentication use cases.
/// Passwords, raw refresh tokens and token hashes are never logged.
/// </summary>
internal sealed partial class AuthService(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext dbContext,
    JwtTokenService jwtTokenService,
    RefreshTokenService refreshTokenService,
    IOptions<RegistrationOptions> registrationOptions,
    ILogger<AuthService> logger) : IAuthService
{
    /// <summary>
    /// Hash of a random password, used to spend the same hashing time on unknown emails
    /// and locked accounts as on real password checks (reduces timing-based enumeration).
    /// </summary>
    private static string? _dummyPasswordHash;

    public async Task<Result<UserResponse>> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!registrationOptions.Value.Enabled)
        {
            return AuthErrors.RegistrationDisabled;
        }

        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return AuthErrors.DuplicateEmail;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            IsActive = true
        };

        // User creation and role assignment succeed or fail together.
        var strategy = dbContext.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var created = await userManager.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return MapRegistrationErrors(created);
            }

            // The role is fixed server-side: public registration can never grant Admin or Manager.
            var roleAssigned = await userManager.AddToRoleAsync(user, RoleNames.Staff);
            if (!roleAssigned.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not assign the '{RoleNames.Staff}' role. Make sure roles are seeded (dotnet run -- --seed).");
            }

            await transaction.CommitAsync(cancellationToken);
            return (Result<UserResponse>)ToUserResponse(user, [RoleNames.Staff]);
        });

        if (result.IsSuccess)
        {
            LogUserRegistered(user.Id);
        }

        return result;
    }

    public async Task<Result<AuthenticationResult>> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        if (user is null)
        {
            SimulatePasswordCheck(request.Password);
            LogLoginFailed(null, "unknown account");
            return AuthErrors.InvalidCredentials;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            SimulatePasswordCheck(request.Password);
            LogLoginFailed(user.Id, "account locked out");
            return AuthErrors.InvalidCredentials;
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            // Counts towards the Identity lockout (5 failures lock the account for 15 minutes).
            await userManager.AccessFailedAsync(user);
            LogLoginFailed(user.Id, "invalid password");
            return AuthErrors.InvalidCredentials;
        }

        if (!user.IsActive)
        {
            LogLoginFailed(user.Id, "account inactive");
            return AuthErrors.AccountInactive;
        }

        if (await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        var result = await IssueSessionAsync(user, ipAddress, cancellationToken);
        LogLoginSucceeded(user.Id);

        return result;
    }

    public async Task<Result<AuthenticationResult>> RefreshAsync(
        string? refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return AuthErrors.InvalidRefreshToken;
        }

        var rotation = await refreshTokenService.RotateAsync(refreshToken, ipAddress, cancellationToken);

        switch (rotation.Status)
        {
            case RefreshTokenRotationStatus.Success:
                break;
            case RefreshTokenRotationStatus.Reused:
                return AuthErrors.RefreshTokenReused;
            default:
                return AuthErrors.InvalidRefreshToken;
        }

        var user = await userManager.FindByIdAsync(rotation.UserId.ToString());
        if (user is not { IsActive: true })
        {
            return AuthErrors.InvalidRefreshToken;
        }

        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var accessToken = jwtTokenService.CreateAccessToken(user, roles);

        return new AuthenticationResult(
            new AuthResponse(accessToken.Token, accessToken.ExpiresAtUtc, ToUserResponse(user, roles)),
            rotation.Token!.Value,
            rotation.Token.ExpiresAtUtc);
    }

    public async Task LogoutAsync(string? refreshToken, string? ipAddress, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        await refreshTokenService.RevokeAsync(refreshToken, RefreshTokenRevocationReason.Logout, ipAddress, cancellationToken);
    }

    public async Task<Result<UserResponse>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not { IsActive: true })
        {
            return AuthErrors.SessionInvalid;
        }

        var roles = await userManager.GetRolesAsync(user);
        return ToUserResponse(user, [.. roles]);
    }

    public async Task<Result> SetupPasswordAsync(SetupPasswordRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Unknown, inactive and invalid-token cases share one response, so the endpoint cannot be
        // used to discover accounts.
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not { IsActive: true })
        {
            return AuthErrors.InvalidPasswordSetup;
        }

        // Verifies the single-use token first, then enforces the password policy, hashes the password
        // and rotates the security stamp, which invalidates the token and any outstanding access tokens.
        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                return AuthErrors.InvalidPasswordSetup;
            }

            var passwordErrors = result.Errors.Where(e => e.Code.StartsWith("Password", StringComparison.Ordinal)).ToList();
            return passwordErrors.Count > 0
                ? AuthErrors.PasswordPolicy(nameof(SetupPasswordRequest.NewPassword), passwordErrors.Select(e => e.Description))
                : AuthErrors.IdentityValidation(GroupErrors(result, string.Empty));
        }

        await refreshTokenService.RevokeAllForUserAsync(
            user.Id, RefreshTokenRevocationReason.PasswordChanged, null, cancellationToken);
        LogPasswordSetUp(user.Id);

        return Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not { IsActive: true })
        {
            return AuthErrors.SessionInvalid;
        }

        // The password change and the revocation of every session commit together.
        var strategy = dbContext.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            // ChangePasswordAsync verifies the current password, enforces the password policy,
            // re-hashes the password and rotates the security stamp. The new stamp makes every
            // previously issued access token fail validation on its next use.
            var changed = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!changed.Succeeded)
            {
                return MapChangePasswordErrors(changed);
            }

            await refreshTokenService.RevokeAllForUserAsync(
                user.Id, RefreshTokenRevocationReason.PasswordChanged, ipAddress, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsSuccess)
        {
            LogPasswordChanged(user.Id);
        }

        return result;
    }

    private async Task<AuthenticationResult> IssueSessionAsync(
        ApplicationUser user,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var accessToken = jwtTokenService.CreateAccessToken(user, roles);
        var refreshToken = refreshTokenService.IssueForNewSession(user.Id, ipAddress);

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthenticationResult(
            new AuthResponse(accessToken.Token, accessToken.ExpiresAtUtc, ToUserResponse(user, roles)),
            refreshToken.Value,
            refreshToken.ExpiresAtUtc);
    }

    private void SimulatePasswordCheck(string password)
    {
        var hasher = userManager.PasswordHasher;
        var dummyUser = new ApplicationUser();
        _dummyPasswordHash ??= hasher.HashPassword(dummyUser, Guid.NewGuid().ToString("N"));
        hasher.VerifyHashedPassword(dummyUser, _dummyPasswordHash, password);
    }

    private static UserResponse ToUserResponse(ApplicationUser user, IReadOnlyList<string> roles) =>
        new(user.Id, user.FirstName, user.LastName, user.Email ?? string.Empty, roles);

    private static Error MapRegistrationErrors(IdentityResult result)
    {
        var codes = result.Errors.Select(e => e.Code).ToHashSet(StringComparer.Ordinal);
        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail))
            || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return AuthErrors.DuplicateEmail;
        }

        var passwordErrors = result.Errors.Where(e => e.Code.StartsWith("Password", StringComparison.Ordinal)).ToList();
        if (passwordErrors.Count > 0)
        {
            return AuthErrors.PasswordPolicy(nameof(RegisterRequest.Password), passwordErrors.Select(e => e.Description));
        }

        return AuthErrors.IdentityValidation(GroupErrors(result, nameof(RegisterRequest.Email)));
    }

    private static Error MapChangePasswordErrors(IdentityResult result)
    {
        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            return AuthErrors.IncorrectCurrentPassword();
        }

        var passwordErrors = result.Errors.Where(e => e.Code.StartsWith("Password", StringComparison.Ordinal)).ToList();
        if (passwordErrors.Count > 0)
        {
            return AuthErrors.PasswordPolicy(nameof(ChangePasswordRequest.NewPassword), passwordErrors.Select(e => e.Description));
        }

        return AuthErrors.IdentityValidation(GroupErrors(result, string.Empty));
    }

    private static Dictionary<string, string[]> GroupErrors(IdentityResult result, string field) =>
        new() { [field] = [.. result.Errors.Select(e => e.Description)] };

    [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "User {UserId} registered with the Staff role.")]
    private partial void LogUserRegistered(Guid userId);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Information, Message = "User {UserId} signed in.")]
    private partial void LogLoginSucceeded(Guid userId);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Warning, Message = "Failed sign-in for user {UserId}: {Reason}.")]
    private partial void LogLoginFailed(Guid? userId, string reason);

    [LoggerMessage(EventId = 3005, Level = LogLevel.Information, Message = "User {UserId} set their password with a setup token.")]
    private partial void LogPasswordSetUp(Guid userId);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Information,
        Message = "User {UserId} changed their password; all refresh tokens were revoked.")]
    private partial void LogPasswordChanged(Guid userId);
}
