using AdminFlow.Application.Features.Authentication.Interfaces;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>
/// Runs once per authenticated request. A single indexed primary-key query rejects tokens
/// of deactivated or deleted users, and tokens issued before a password change.
/// </summary>
internal sealed class UserSessionValidator(ApplicationDbContext dbContext) : IUserSessionValidator
{
    public async Task<bool> IsValidAsync(Guid userId, string? securityStampHash, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || string.IsNullOrEmpty(securityStampHash))
        {
            return false;
        }

        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.SecurityStamp })
            .SingleOrDefaultAsync(cancellationToken);

        return user is { IsActive: true }
            && TokenHashing.FixedTimeEquals(TokenHashing.HashSecurityStamp(user.SecurityStamp), securityStampHash);
    }
}
