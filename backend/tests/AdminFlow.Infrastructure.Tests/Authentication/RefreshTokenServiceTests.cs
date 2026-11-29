using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Authentication;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Tests.Authentication;

/// <summary>
/// Refresh-token persistence, rotation, reuse detection and concurrency against SQLite,
/// which enforces the optimistic-concurrency WHERE clause like SQL Server does.
/// </summary>
public sealed class RefreshTokenServiceTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private RefreshTokenService CreateService(ApplicationDbContext context) =>
        new(context, Options.Create(new RefreshTokenOptions { LifetimeDays = 7 }), _database.Clock,
            NullLogger<RefreshTokenService>.Instance);

    private async Task<Guid> CreateUserAsync(bool isActive = true)
    {
        await using var context = _database.CreateContext();
        var user = new ApplicationUser
        {
            UserName = $"{Guid.NewGuid():N}@example.com",
            Email = $"{Guid.NewGuid():N}@example.com",
            FirstName = "Test",
            LastName = "User",
            IsActive = isActive
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private async Task<string> IssueAsync(Guid userId)
    {
        await using var context = _database.CreateContext();
        var issued = CreateService(context).IssueForNewSession(userId, "127.0.0.1");
        await context.SaveChangesAsync();
        return issued.Value;
    }

    [Fact]
    public async Task Only_a_sha256_hash_of_the_token_is_stored()
    {
        var userId = await CreateUserAsync();
        var raw = await IssueAsync(userId);

        await using var context = _database.CreateContext();
        var stored = await context.RefreshTokens.SingleAsync();

        Assert.Equal(86, raw.Length); // 64 random bytes, Base64Url
        Assert.Equal(TokenHashing.HashRefreshToken(raw), stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
        Assert.NotEqual(raw, stored.TokenHash);
        Assert.False(await context.RefreshTokens.AnyAsync(t => t.TokenHash == raw || t.ReplacedByTokenHash == raw));
        Assert.Equal(_database.Clock.GetUtcNow().UtcDateTime.AddDays(7), stored.ExpiresAt);
    }

    [Fact]
    public void Generated_tokens_are_unique()
    {
        var tokens = Enumerable.Range(0, 1000).Select(_ => TokenHashing.GenerateRefreshToken()).ToHashSet();
        Assert.Equal(1000, tokens.Count);
    }

    [Fact]
    public async Task Rotation_revokes_the_old_token_and_keeps_the_family_and_expiry()
    {
        var userId = await CreateUserAsync();
        var raw = await IssueAsync(userId);

        await using (var context = _database.CreateContext())
        {
            var result = await CreateService(context).RotateAsync(raw, "10.0.0.1", CancellationToken.None);

            Assert.Equal(RefreshTokenRotationStatus.Success, result.Status);
            Assert.Equal(userId, result.UserId);
            Assert.NotEqual(raw, result.Token!.Value);
        }

        await using var verify = _database.CreateContext();
        var tokens = await verify.RefreshTokens.OrderBy(t => t.RevokedAt == null).ToListAsync();

        Assert.Equal(2, tokens.Count);
        var (old, successor) = (tokens[0], tokens[1]);
        Assert.Equal(RefreshTokenRevocationReason.Rotated, old.RevocationReason);
        Assert.Equal(successor.TokenHash, old.ReplacedByTokenHash);
        Assert.Equal(old.FamilyId, successor.FamilyId);
        Assert.Equal(old.ExpiresAt, successor.ExpiresAt);
        Assert.Null(successor.RevokedAt);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_whole_family_but_not_other_sessions()
    {
        var userId = await CreateUserAsync();
        var firstSession = await IssueAsync(userId);
        var otherSession = await IssueAsync(userId);

        await using (var context = _database.CreateContext())
        {
            await CreateService(context).RotateAsync(firstSession, null, CancellationToken.None);
        }

        await using (var context = _database.CreateContext())
        {
            var reuse = await CreateService(context).RotateAsync(firstSession, "203.0.113.9", CancellationToken.None);
            Assert.Equal(RefreshTokenRotationStatus.Reused, reuse.Status);
        }

        await using var verify = _database.CreateContext();
        var otherHash = TokenHashing.HashRefreshToken(otherSession);
        var other = await verify.RefreshTokens.SingleAsync(t => t.TokenHash == otherHash);
        var family = await verify.RefreshTokens.Where(t => t.FamilyId != other.FamilyId).ToListAsync();

        Assert.Equal(2, family.Count);
        Assert.All(family, t => Assert.NotNull(t.RevokedAt));
        Assert.Contains(family, t => t.RevocationReason == RefreshTokenRevocationReason.ReuseDetected);
        Assert.Null(other.RevokedAt);
    }

    [Fact]
    public async Task Concurrent_rotation_of_the_same_token_lets_only_one_request_succeed()
    {
        var userId = await CreateUserAsync();
        var raw = await IssueAsync(userId);

        // Both requests read the token while it is still active...
        await using var contextA = _database.CreateContext();
        await using var contextB = _database.CreateContext();
        _ = await contextA.RefreshTokens.SingleAsync();
        _ = await contextB.RefreshTokens.SingleAsync();

        // ...request A rotates first; request B still holds the stale, "active" copy.
        var first = await CreateService(contextA).RotateAsync(raw, null, CancellationToken.None);
        var second = await CreateService(contextB).RotateAsync(raw, null, CancellationToken.None);

        Assert.Equal(RefreshTokenRotationStatus.Success, first.Status);
        Assert.Equal(RefreshTokenRotationStatus.Reused, second.Status);

        // The loser is treated as reuse, so the successor issued to A is revoked too.
        await using var verify = _database.CreateContext();
        Assert.Equal(2, await verify.RefreshTokens.CountAsync());
        Assert.False(await verify.RefreshTokens.AnyAsync(t => t.RevokedAt == null));
    }

    [Fact]
    public async Task Expired_tokens_are_rejected_without_rotation()
    {
        var userId = await CreateUserAsync();
        var raw = await IssueAsync(userId);
        _database.Clock.Advance(TimeSpan.FromDays(8));

        await using var context = _database.CreateContext();
        var result = await CreateService(context).RotateAsync(raw, null, CancellationToken.None);

        Assert.Equal(RefreshTokenRotationStatus.Expired, result.Status);
        Assert.Equal(1, await context.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task Tokens_of_inactive_users_are_rejected_and_revoked()
    {
        var userId = await CreateUserAsync(isActive: false);
        var raw = await IssueAsync(userId);

        await using var context = _database.CreateContext();
        var result = await CreateService(context).RotateAsync(raw, null, CancellationToken.None);

        Assert.Equal(RefreshTokenRotationStatus.UserInactive, result.Status);
        var stored = await context.RefreshTokens.AsNoTracking().SingleAsync();
        Assert.Equal(RefreshTokenRevocationReason.UserInactive, stored.RevocationReason);
    }

    [Fact]
    public async Task Logged_out_token_is_rejected_without_triggering_reuse_detection()
    {
        var userId = await CreateUserAsync();
        var raw = await IssueAsync(userId);

        await using (var context = _database.CreateContext())
        {
            await CreateService(context).RevokeAsync(raw, RefreshTokenRevocationReason.Logout, null, CancellationToken.None);
        }

        await using var verify = _database.CreateContext();
        var result = await CreateService(verify).RotateAsync(raw, null, CancellationToken.None);

        Assert.Equal(RefreshTokenRotationStatus.Revoked, result.Status);
        var stored = await verify.RefreshTokens.AsNoTracking().SingleAsync();
        Assert.Equal(RefreshTokenRevocationReason.Logout, stored.RevocationReason);
    }

    [Fact]
    public async Task Unknown_tokens_are_not_found()
    {
        await using var context = _database.CreateContext();
        var result = await CreateService(context).RotateAsync(TokenHashing.GenerateRefreshToken(), null, CancellationToken.None);

        Assert.Equal(RefreshTokenRotationStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task Revoke_all_for_user_ends_every_active_session()
    {
        var userId = await CreateUserAsync();
        await IssueAsync(userId);
        await IssueAsync(userId);

        await using var context = _database.CreateContext();
        var revoked = await CreateService(context).RevokeAllForUserAsync(
            userId, RefreshTokenRevocationReason.PasswordChanged, null, CancellationToken.None);

        Assert.Equal(2, revoked);
        Assert.All(await context.RefreshTokens.AsNoTracking().ToListAsync(),
            t => Assert.Equal(RefreshTokenRevocationReason.PasswordChanged, t.RevocationReason));
    }
}
