using Microsoft.AspNetCore.Identity;

namespace AdminFlow.Infrastructure.Identity;

/// <summary>
/// AdminFlow security role.
/// </summary>
public sealed class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName, string? description = null)
        : base(roleName)
    {
        Description = description;
    }

    public string? Description { get; set; }

    /// <summary>UTC. Populated automatically when the role is first saved.</summary>
    public DateTime CreatedAt { get; set; }
}
