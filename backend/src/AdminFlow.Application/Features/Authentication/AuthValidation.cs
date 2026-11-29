namespace AdminFlow.Application.Features.Authentication;

/// <summary>
/// Input limits shared by the authentication DTOs. They match the database column
/// lengths and the Identity password policy configured in Infrastructure.
/// </summary>
public static class AuthValidation
{
    public const int NameMaxLength = 100;
    public const int EmailMaxLength = 256;
    public const int PasswordMinLength = 8;

    /// <summary>An upper bound stops very large inputs from being sent to the password hasher.</summary>
    public const int PasswordMaxLength = 128;
}
