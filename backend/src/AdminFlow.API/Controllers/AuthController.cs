using System.Security.Claims;
using AdminFlow.API.Authentication;
using AdminFlow.API.Common;
using AdminFlow.API.Configuration;
using AdminFlow.Application.Features.Authentication;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Application.Features.Authentication.Interfaces;
using AdminFlow.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AdminFlow.API.Controllers;

/// <summary>
/// Registration, sign-in, token refresh, sign-out and password management.
/// Access tokens are returned in the body; refresh tokens only ever travel in an
/// HttpOnly cookie scoped to <c>/api/v1/auth</c>.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IAuthService authService, RefreshTokenCookie refreshTokenCookie) : ControllerBase
{
    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>Creates a Staff account. Disabled unless <c>Registration:Enabled</c> is true.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error);
    }

    /// <summary>Signs in. Returns an access token and sets the refresh-token cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, ClientIp, cancellationToken);
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        refreshTokenCookie.Write(Response, result.Value.RefreshToken, result.Value.RefreshTokenExpiresAtUtc);
        return Ok(result.Value.Response);
    }

    /// <summary>
    /// Exchanges the refresh-token cookie for a new access token and a rotated cookie.
    /// Requires the <c>X-Requested-With: XMLHttpRequest</c> header.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [RequireCsrfHeader]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var result = await authService.RefreshAsync(refreshTokenCookie.Read(Request), ClientIp, cancellationToken);
        if (!result.IsSuccess)
        {
            refreshTokenCookie.Clear(Response);
            return this.ToProblem(result.Error);
        }

        refreshTokenCookie.Write(Response, result.Value.RefreshToken, result.Value.RefreshTokenExpiresAtUtc);
        return Ok(result.Value.Response);
    }

    /// <summary>
    /// Revokes the current refresh token and clears the cookie. Always succeeds. The access
    /// token stays valid until it expires (at most <c>Jwt:AccessTokenExpirationMinutes</c>).
    /// Requires the <c>X-Requested-With: XMLHttpRequest</c> header.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [RequireCsrfHeader]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(refreshTokenCookie.Read(Request), ClientIp, cancellationToken);
        refreshTokenCookie.Clear(Response);

        return NoContent();
    }

    /// <summary>
    /// Completes an administrator invitation: sets the password using the single-use setup token from
    /// <c>POST /api/v1/users</c>. The response is identical for unknown emails and invalid or expired tokens.
    /// </summary>
    [HttpPost("setup-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> SetupPassword(SetupPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.SetupPasswordAsync(request, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error);
    }

    /// <summary>Returns the signed-in user and their current roles.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return this.ToProblem(AuthErrors.SessionInvalid);
        }

        var result = await authService.GetCurrentUserAsync(userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>
    /// Changes the password and ends all sessions: every refresh token is revoked, and existing
    /// access tokens stop working because the security stamp changed. Sign in again afterwards.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        // The user is always taken from the validated token, never from the request body.
        if (!TryGetUserId(out var userId))
        {
            return this.ToProblem(AuthErrors.SessionInvalid);
        }

        var result = await authService.ChangePasswordAsync(userId, request, ClientIp, cancellationToken);
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        refreshTokenCookie.Clear(Response);
        return NoContent();
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(AdminFlowClaimTypes.Subject), out userId);
}
