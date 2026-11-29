using AdminFlow.Domain.Entities;

namespace AdminFlow.Domain.Tests.Entities;

public sealed class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private static RefreshToken NewToken() =>
        new(Guid.NewGuid(), "hash-value", Now.AddDays(7), createdByIp: "127.0.0.1");

    [Fact]
    public void New_token_is_active_until_it_expires()
    {
        var token = NewToken();

        Assert.True(token.IsActive(Now));
        Assert.False(token.IsRevoked);
        Assert.True(token.IsExpired(Now.AddDays(7)));
        Assert.False(token.IsActive(Now.AddDays(8)));
    }

    [Fact]
    public void Token_requires_user_hash_and_utc_expiry()
    {
        Assert.Throws<ArgumentException>(() => new RefreshToken(Guid.Empty, "hash", Now));
        Assert.ThrowsAny<ArgumentException>(() => new RefreshToken(Guid.NewGuid(), " ", Now));
        Assert.Throws<ArgumentException>(() =>
            new RefreshToken(Guid.NewGuid(), "hash", DateTime.SpecifyKind(Now, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void Revoking_records_details_once()
    {
        var token = NewToken();

        token.Revoke(Now, "10.0.0.1", "next-hash");
        token.Revoke(Now.AddMinutes(5), "10.0.0.2", "other-hash");

        Assert.False(token.IsActive(Now));
        Assert.Equal(Now, token.RevokedAt);
        Assert.Equal("10.0.0.1", token.RevokedByIp);
        Assert.Equal("next-hash", token.ReplacedByTokenHash);
    }
}
