using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Tests.Entities;

public sealed class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid FamilyId = Guid.NewGuid();

    private static RefreshToken NewToken() =>
        new(Guid.NewGuid(), "hash-value", Now.AddDays(7), FamilyId, createdByIp: "127.0.0.1");

    [Fact]
    public void New_token_is_active_until_it_expires()
    {
        var token = NewToken();

        Assert.True(token.IsActive(Now));
        Assert.False(token.IsRevoked);
        Assert.Null(token.RevocationReason);
        Assert.Equal(FamilyId, token.FamilyId);
        Assert.True(token.IsExpired(Now.AddDays(7)));
        Assert.False(token.IsActive(Now.AddDays(8)));
    }

    [Fact]
    public void Token_requires_user_family_hash_and_utc_expiry()
    {
        Assert.Throws<ArgumentException>(() => new RefreshToken(Guid.Empty, "hash", Now, FamilyId));
        Assert.Throws<ArgumentException>(() => new RefreshToken(Guid.NewGuid(), "hash", Now, Guid.Empty));
        Assert.ThrowsAny<ArgumentException>(() => new RefreshToken(Guid.NewGuid(), " ", Now, FamilyId));
        Assert.Throws<ArgumentException>(() =>
            new RefreshToken(Guid.NewGuid(), "hash", DateTime.SpecifyKind(Now, DateTimeKind.Unspecified), FamilyId));
    }

    [Fact]
    public void Revoking_records_details_once()
    {
        var token = NewToken();

        token.Revoke(Now, RefreshTokenRevocationReason.Logout, "10.0.0.1");
        token.Revoke(Now.AddMinutes(5), RefreshTokenRevocationReason.ReuseDetected, "10.0.0.2", "other-hash");

        Assert.False(token.IsActive(Now));
        Assert.Equal(Now, token.RevokedAt);
        Assert.Equal(RefreshTokenRevocationReason.Logout, token.RevocationReason);
        Assert.Equal("10.0.0.1", token.RevokedByIp);
        Assert.Null(token.ReplacedByTokenHash);
    }

    [Fact]
    public void Rotation_revokes_the_token_and_returns_a_successor_in_the_same_family()
    {
        var token = NewToken();

        var successor = token.Rotate("next-hash", Now, token.ExpiresAt, "10.0.0.1");

        Assert.Equal(RefreshTokenRevocationReason.Rotated, token.RevocationReason);
        Assert.Equal("next-hash", token.ReplacedByTokenHash);
        Assert.False(token.IsActive(Now));

        Assert.True(successor.IsActive(Now));
        Assert.Equal(token.UserId, successor.UserId);
        Assert.Equal(token.FamilyId, successor.FamilyId);
        Assert.Equal("next-hash", successor.TokenHash);
        Assert.Equal(token.ExpiresAt, successor.ExpiresAt);
    }

    [Fact]
    public void Revoked_or_expired_tokens_cannot_be_rotated()
    {
        var revoked = NewToken();
        revoked.Revoke(Now, RefreshTokenRevocationReason.Logout);

        Assert.Throws<DomainException>(() => revoked.Rotate("x", Now, Now.AddDays(1)));
        Assert.Throws<DomainException>(() => NewToken().Rotate("x", Now.AddDays(8), Now.AddDays(9)));
    }
}
