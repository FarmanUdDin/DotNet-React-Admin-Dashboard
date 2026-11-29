namespace AdminFlow.Domain.Enums;

/// <summary>
/// Why a <see cref="Entities.RefreshToken"/> was revoked. Persisted as text for security auditing.
/// </summary>
public enum RefreshTokenRevocationReason
{
    /// <summary>Exchanged for a new token during a normal refresh.</summary>
    Rotated = 0,

    /// <summary>The user signed out.</summary>
    Logout = 1,

    /// <summary>A revoked token from the same family was presented again, which indicates theft.</summary>
    ReuseDetected = 2,

    /// <summary>The user changed their password, so all sessions were ended.</summary>
    PasswordChanged = 3,

    /// <summary>The user account is deactivated.</summary>
    UserInactive = 4
}
