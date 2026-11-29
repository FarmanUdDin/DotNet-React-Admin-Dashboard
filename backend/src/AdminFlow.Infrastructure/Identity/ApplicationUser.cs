using AdminFlow.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace AdminFlow.Infrastructure.Identity;

/// <summary>
/// AdminFlow user account. Built-in Identity members (UserName, Email, PasswordHash,
/// PhoneNumber, lockout fields, ...) are inherited and not duplicated here.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    /// <summary>UTC. Populated automatically when the user is first saved.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>UTC. Updated automatically whenever the user is saved.</summary>
    public DateTime UpdatedAt { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; } = [];
}
