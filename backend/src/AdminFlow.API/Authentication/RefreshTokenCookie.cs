using Microsoft.Extensions.Options;

namespace AdminFlow.API.Authentication;

/// <summary>Refresh-token cookie settings, bound from <c>RefreshToken:Cookie</c>.</summary>
public sealed class RefreshTokenCookieOptions
{
    public const string SectionName = "RefreshToken:Cookie";

    /// <summary>The <c>__Secure-</c> prefix makes browsers reject the cookie unless it is Secure.</summary>
    public string Name { get; set; } = "__Secure-AdminFlow-RefreshToken";

    /// <summary>
    /// <c>Strict</c> by default: the cookie is never sent on cross-site requests. Use <c>Lax</c>
    /// or <c>None</c> only if the frontend is deployed on a different site, and keep the CSRF checks.
    /// </summary>
    public SameSiteMode SameSite { get; set; } = SameSiteMode.Strict;

    /// <summary>Only the authentication endpoints receive the cookie.</summary>
    public string Path { get; set; } = "/api/v1/auth";
}

/// <summary>
/// Reads and writes the HttpOnly refresh-token cookie. The raw token never appears in a
/// response body, so JavaScript cannot read it.
/// </summary>
public sealed class RefreshTokenCookie(IOptions<RefreshTokenCookieOptions> options)
{
    private RefreshTokenCookieOptions Settings => options.Value;

    public string? Read(HttpRequest request) => request.Cookies[Settings.Name];

    public void Write(HttpResponse response, string refreshToken, DateTime expiresAtUtc) =>
        response.Cookies.Append(Settings.Name, refreshToken, CreateOptions(new DateTimeOffset(expiresAtUtc, TimeSpan.Zero)));

    public void Clear(HttpResponse response) =>
        response.Cookies.Delete(Settings.Name, CreateOptions(expires: null));

    private CookieOptions CreateOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = Settings.SameSite,
        Path = Settings.Path,
        Expires = expires,
        IsEssential = true
        // No Domain attribute: the cookie is host-only.
    };
}
