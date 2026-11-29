using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A refresh token issued to a user. Only a cryptographic hash of the token is
/// stored; the raw token value is never persisted.
/// </summary>
/// <remarks>
/// The owning user is an ASP.NET Core Identity type defined in Infrastructure, so
/// the domain refers to it by <see cref="UserId"/> only.
/// Issuing and rotating tokens is implemented in Milestone 3.
/// </remarks>
public sealed class RefreshToken : BaseEntity
{
    private RefreshToken()
    {
        // Required by EF Core.
    }

    public RefreshToken(Guid userId, string tokenHash, DateTime expiresAt, string? createdByIp = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A refresh token must belong to a user.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (expiresAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Expiry must be expressed in UTC.", nameof(expiresAt));
        }

        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedByIp = createdByIp;
    }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }

    /// <summary>Set by the persistence layer when the token is first saved.</summary>
    public DateTime CreatedAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public string? CreatedByIp { get; private set; }

    public string? RevokedByIp { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    /// <summary>
    /// Revokes the token. Revoking an already revoked token keeps the original revocation details.
    /// </summary>
    public void Revoke(DateTime utcNow, string? revokedByIp = null, string? replacedByTokenHash = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = utcNow;
        RevokedByIp = revokedByIp;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}
