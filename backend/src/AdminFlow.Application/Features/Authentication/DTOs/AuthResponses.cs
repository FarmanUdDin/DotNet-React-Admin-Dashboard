namespace AdminFlow.Application.Features.Authentication.DTOs;

/// <summary>
/// Safe public view of a user. Never contains password hashes, security stamps,
/// token hashes or other Identity internals.
/// </summary>
public sealed record UserResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    IReadOnlyList<string> Roles);

/// <summary>
/// Returned by login and refresh. The refresh token is deliberately absent: it is
/// delivered only in an HttpOnly cookie so JavaScript can never read it.
/// </summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    UserResponse User)
{
    public string TokenType => "Bearer";
}
