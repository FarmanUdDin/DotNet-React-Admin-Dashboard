using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Authentication.DTOs;

namespace AdminFlow.Application.Features.Authentication.Interfaces;

/// <summary>
/// Authentication use cases. Implemented in Infrastructure, where the ASP.NET Core
/// Identity types live.
/// </summary>
public interface IAuthService
{
    Task<Result<UserResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<Result<AuthenticationResult>> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Rotates the refresh token and issues a new access token.</summary>
    Task<Result<AuthenticationResult>> RefreshAsync(
        string? refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>Revokes the refresh token if it is active. Succeeds even if it is missing or already invalid.</summary>
    Task LogoutAsync(string? refreshToken, string? ipAddress, CancellationToken cancellationToken = default);

    Task<Result<UserResponse>> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the password of an administrator-created account using its setup token, then ends
    /// any existing sessions. The response is the same for unknown emails and invalid tokens.
    /// </summary>
    Task<Result> SetupPasswordAsync(SetupPasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes the password and ends every session of the user.</summary>
    Task<Result> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// A successful sign-in or refresh. <see cref="RefreshToken"/> is the raw value for the
/// HttpOnly cookie and must never be logged or put in a response body.
/// </summary>
public sealed record AuthenticationResult(
    AuthResponse Response,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc);
