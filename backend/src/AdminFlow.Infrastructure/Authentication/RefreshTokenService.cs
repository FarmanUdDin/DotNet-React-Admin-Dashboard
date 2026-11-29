using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>A newly issued refresh token: the raw value (for the cookie only) and its UTC expiry.</summary>
internal sealed record IssuedRefreshToken(string Value, DateTime ExpiresAtUtc);

internal enum RefreshTokenRotationStatus
{
    Success,
    NotFound,
    Expired,

    /// <summary>Revoked by logout, password change or deactivation: rejected, no alarm.</summary>
    Revoked,

    /// <summary>A rotated token was presented again: the family has been revoked.</summary>
    Reused,
    UserInactive
}

internal sealed record RefreshTokenRotationResult(
    RefreshTokenRotationStatus Status,
    Guid UserId = default,
    IssuedRefreshToken? Token = null);

/// <summary>
/// Issues, rotates and revokes refresh tokens. Only SHA-256 hashes are persisted, and raw
/// tokens and hashes are never logged.
/// </summary>
internal sealed partial class RefreshTokenService(
    ApplicationDbContext dbContext,
    IOptions<RefreshTokenOptions> options,
    TimeProvider timeProvider,
    ILogger<RefreshTokenService> logger)
{
    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Starts a new token family for a fresh sign-in. The token is added to the context;
    /// the caller saves it.
    /// </summary>
    public IssuedRefreshToken IssueForNewSession(Guid userId, string? ipAddress)
    {
        var rawToken = TokenHashing.GenerateRefreshToken();
        var expiresAt = UtcNow.AddDays(options.Value.LifetimeDays);

        dbContext.RefreshTokens.Add(new RefreshToken(
            userId,
            TokenHashing.HashRefreshToken(rawToken),
            expiresAt,
            familyId: Guid.NewGuid(),
            ipAddress));

        return new IssuedRefreshToken(rawToken, expiresAt);
    }

    /// <summary>
    /// Exchanges an active refresh token for its successor in one atomic save: revoking the
    /// old token and inserting the new one happen in a single transaction. The revocation is
    /// guarded by an optimistic-concurrency check on <c>RevokedAt</c>, so if two requests
    /// present the same token at the same time, exactly one succeeds. The loser is treated
    /// as reuse.
    /// </summary>
    public async Task<RefreshTokenRotationResult> RotateAsync(
        string rawToken,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var hash = TokenHashing.HashRefreshToken(rawToken);

        var token = await dbContext.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (token is null)
        {
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.NotFound);
        }

        if (token.IsRevoked)
        {
            // A token that was rotated has been exchanged already: presenting it again means
            // someone else holds a copy of it, so the whole family is revoked. Tokens revoked
            // for any other reason (logout, password change, ...) belong to sessions that are
            // already over and are simply rejected.
            if (token.RevocationReason != RefreshTokenRevocationReason.Rotated)
            {
                return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Revoked, token.UserId);
            }

            await HandleReuseAsync(token, ipAddress, cancellationToken);
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Reused, token.UserId);
        }

        if (token.IsExpired(now))
        {
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Expired, token.UserId);
        }

        var userIsActive = await dbContext.Users
            .Where(u => u.Id == token.UserId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        if (userIsActive != true)
        {
            await RevokeAllForUserAsync(token.UserId, RefreshTokenRevocationReason.UserInactive, ipAddress, cancellationToken);
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.UserInactive, token.UserId);
        }

        var newRawToken = TokenHashing.GenerateRefreshToken();

        // The successor keeps the original expiry, so a session has an absolute lifetime.
        var successor = token.Rotate(TokenHashing.HashRefreshToken(newRawToken), now, token.ExpiresAt, ipAddress);
        dbContext.RefreshTokens.Add(successor);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated or revoked this token between our read and our write.
            dbContext.ChangeTracker.Clear();
            LogConcurrentUse(token.UserId, token.FamilyId);
            var revoked = await RevokeFamilyAsync(token.FamilyId, ipAddress, cancellationToken);
            LogReuseDetected(token.UserId, token.FamilyId, token.Id, revoked);

            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Reused, token.UserId);
        }

        return new RefreshTokenRotationResult(
            RefreshTokenRotationStatus.Success,
            token.UserId,
            new IssuedRefreshToken(newRawToken, successor.ExpiresAt));
    }

    /// <summary>Revokes the token if it is active; unknown or inactive tokens are ignored.</summary>
    public async Task RevokeAsync(
        string rawToken,
        RefreshTokenRevocationReason reason,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var hash = TokenHashing.HashRefreshToken(rawToken);
        var now = UtcNow;

        await dbContext.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.RevokedAt, now)
                    .SetProperty(t => t.RevocationReason, reason)
                    .SetProperty(t => t.RevokedByIp, ipAddress),
                cancellationToken);
    }

    /// <summary>Revokes every active refresh token of the user, ending all of their sessions.</summary>
    public Task<int> RevokeAllForUserAsync(
        Guid userId,
        RefreshTokenRevocationReason reason,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var now = UtcNow;

        return dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.RevokedAt, now)
                    .SetProperty(t => t.RevocationReason, reason)
                    .SetProperty(t => t.RevokedByIp, ipAddress),
                cancellationToken);
    }

    private async Task HandleReuseAsync(RefreshToken token, string? ipAddress, CancellationToken cancellationToken)
    {
        var revoked = await RevokeFamilyAsync(token.FamilyId, ipAddress, cancellationToken);
        LogReuseDetected(token.UserId, token.FamilyId, token.Id, revoked);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, string? ipAddress, CancellationToken cancellationToken)
    {
        var now = UtcNow;

        return dbContext.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.RevokedAt, now)
                    .SetProperty(t => t.RevocationReason, RefreshTokenRevocationReason.ReuseDetected)
                    .SetProperty(t => t.RevokedByIp, ipAddress),
                cancellationToken);
    }

    [LoggerMessage(
        EventId = 4001,
        Level = LogLevel.Warning,
        Message = "SECURITY: revoked refresh token {TokenId} was presented again for user {UserId}. " +
                  "Token family {FamilyId} revoked ({RevokedCount} active tokens). The user must sign in again.")]
    private partial void LogReuseDetected(Guid userId, Guid familyId, Guid tokenId, int revokedCount);

    [LoggerMessage(
        EventId = 4002,
        Level = LogLevel.Warning,
        Message = "SECURITY: concurrent use of the same refresh token detected for user {UserId}, family {FamilyId}.")]
    private partial void LogConcurrentUse(Guid userId, Guid familyId);
}
