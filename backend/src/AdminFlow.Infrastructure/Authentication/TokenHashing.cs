using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>
/// Cryptographic helpers for refresh tokens and security-stamp claims.
/// </summary>
internal static class TokenHashing
{
    /// <summary>512 bits of entropy per refresh token.</summary>
    private const int RefreshTokenBytes = 64;

    /// <summary>
    /// A new refresh token from the OS cryptographically secure RNG, URL-safe Base64 (86 characters).
    /// </summary>
    public static string GenerateRefreshToken() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RefreshTokenBytes));

    /// <summary>
    /// SHA-256 of the token as upper-case hex (64 characters). The token is already high-entropy
    /// random data, so a fast unsalted hash is sufficient: there is nothing to brute-force.
    /// Lookup is an indexed equality match on the hash, so the raw value is never compared or stored.
    /// </summary>
    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>
    /// A short, non-reversible fingerprint of the Identity security stamp for the <c>sst</c> claim.
    /// The stamp itself is never placed in a token.
    /// </summary>
    public static string HashSecurityStamp(string? securityStamp) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? string.Empty)).AsSpan(0, 16));

    /// <summary>Constant-time comparison of two ASCII hash strings.</summary>
    public static bool FixedTimeEquals(string? left, string? right) =>
        left is not null
        && right is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
}
