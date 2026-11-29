using AdminFlow.Domain.Common;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A refresh token issued to a user. Only a cryptographic hash of the token is
/// stored; the raw token value is never persisted.
/// </summary>
/// <remarks>
/// <para>
/// The owning user is an ASP.NET Core Identity type defined in Infrastructure, so
/// the domain refers to it by <see cref="UserId"/> only.
/// </para>
/// <para>
/// Every sign-in starts a new token <see cref="FamilyId">family</see>; each refresh
/// rotates the current token into a successor in the same family. Presenting a revoked
/// token again means the family may be compromised, so the whole family is revoked.
/// </para>
/// </remarks>
public sealed class RefreshToken : BaseEntity
{
    private RefreshToken()
    {
        // Required by EF Core.
    }

    public RefreshToken(
        Guid userId,
        string tokenHash,
        DateTime expiresAt,
        Guid familyId,
        string? createdByIp = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A refresh token must belong to a user.", nameof(userId));
        }

        if (familyId == Guid.Empty)
        {
            throw new ArgumentException("A refresh token must belong to a token family.", nameof(familyId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (expiresAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Expiry must be expressed in UTC.", nameof(expiresAt));
        }

        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        FamilyId = familyId;
        CreatedByIp = createdByIp;
    }

    public Guid UserId { get; private set; }

    /// <summary>Identifies the chain of rotated tokens that started with one sign-in.</summary>
    public Guid FamilyId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }

    /// <summary>Set by the persistence layer when the token is first saved.</summary>
    public DateTime CreatedAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public RefreshTokenRevocationReason? RevocationReason { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public string? CreatedByIp { get; private set; }

    public string? RevokedByIp { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    /// <summary>
    /// Revokes the token. Revoking an already revoked token keeps the original revocation details.
    /// </summary>
    public void Revoke(
        DateTime utcNow,
        RefreshTokenRevocationReason reason,
        string? revokedByIp = null,
        string? replacedByTokenHash = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = utcNow;
        RevocationReason = reason;
        RevokedByIp = revokedByIp;
        ReplacedByTokenHash = replacedByTokenHash;
    }

    /// <summary>
    /// Revokes this token and returns its successor in the same family.
    /// </summary>
    /// <exception cref="DomainException">The token is revoked or expired.</exception>
    public RefreshToken Rotate(string newTokenHash, DateTime utcNow, DateTime newExpiresAt, string? ipAddress = null)
    {
        if (!IsActive(utcNow))
        {
            throw new DomainException("Only an active refresh token can be rotated.");
        }

        var successor = new RefreshToken(UserId, newTokenHash, newExpiresAt, FamilyId, ipAddress);
        Revoke(utcNow, RefreshTokenRevocationReason.Rotated, ipAddress, newTokenHash);

        return successor;
    }
}
