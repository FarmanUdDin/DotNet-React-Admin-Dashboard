using AdminFlow.Application.Common.Results;

namespace AdminFlow.Application.Features.Authentication;

/// <summary>
/// Expected authentication failures. Messages are deliberately generic where a more
/// specific message would reveal whether an account exists.
/// </summary>
public static class AuthErrors
{
    /// <summary>
    /// Used for unknown email, wrong password and locked-out accounts alike, so the
    /// response never reveals which one applies.
    /// </summary>
    public static readonly Error InvalidCredentials = new(
        "auth.invalid_credentials",
        "The email or password is incorrect, or the account is temporarily locked.",
        ErrorType.Unauthorized);

    /// <summary>Only returned after the correct password was supplied.</summary>
    public static readonly Error AccountInactive = new(
        "auth.account_inactive",
        "This account has been deactivated. Contact an administrator.",
        ErrorType.Forbidden);

    public static readonly Error RegistrationDisabled = new(
        "auth.registration_disabled",
        "Public registration is disabled. Ask an administrator to create your account.",
        ErrorType.Forbidden);

    public static readonly Error DuplicateEmail = new(
        "auth.duplicate_email",
        "An account with this email address already exists.",
        ErrorType.Conflict);

    public static readonly Error InvalidRefreshToken = new(
        "auth.invalid_refresh_token",
        "The session is invalid or has expired. Please sign in again.",
        ErrorType.Unauthorized);

    public static readonly Error RefreshTokenReused = new(
        "auth.refresh_token_reused",
        "This session was ended for security reasons. Please sign in again.",
        ErrorType.Unauthorized);

    public static readonly Error SessionInvalid = new(
        "auth.session_invalid",
        "The user session is no longer valid.",
        ErrorType.Unauthorized);

    public static readonly Error InvalidPasswordSetup = new(
        "auth.invalid_password_setup",
        "The password setup link is invalid or has expired. Ask an administrator for a new one.",
        ErrorType.Validation);

    public static Error PasswordPolicy(string field, IEnumerable<string> messages) =>
        Error.Validation(
            "auth.password_policy",
            "The password does not meet the password requirements.",
            new Dictionary<string, string[]> { [field] = [.. messages] });

    public static Error IncorrectCurrentPassword() =>
        Error.Validation(
            "auth.incorrect_password",
            "The current password is incorrect.",
            new Dictionary<string, string[]> { ["CurrentPassword"] = ["The current password is incorrect."] });

    public static Error IdentityValidation(IReadOnlyDictionary<string, string[]> errors) =>
        Error.Validation("auth.validation_failed", "One or more validation errors occurred.", errors);
}
