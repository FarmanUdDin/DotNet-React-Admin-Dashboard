using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>Refresh-token settings, bound from the <c>RefreshToken</c> configuration section.</summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    /// <summary>
    /// Absolute lifetime of a sign-in session. Rotation does not extend it, so a
    /// session always ends this many days after the user signed in.
    /// </summary>
    [Range(1, 90)]
    public int LifetimeDays { get; set; } = 7;
}

/// <summary>Public self-registration policy, bound from the <c>Registration</c> section.</summary>
public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    /// <summary>
    /// Disabled by default: in an admin dashboard, accounts are normally created by an
    /// administrator. When enabled, new accounts always receive the Staff role.
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>Claim names written to AdminFlow access tokens.</summary>
public static class AdminFlowClaimTypes
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Role = "role";
    public const string JwtId = "jti";

    /// <summary>
    /// A hash of the user's Identity security stamp. The stamp changes when the password
    /// changes, which makes outstanding access tokens invalid immediately.
    /// </summary>
    public const string SecurityStamp = "sst";
}
