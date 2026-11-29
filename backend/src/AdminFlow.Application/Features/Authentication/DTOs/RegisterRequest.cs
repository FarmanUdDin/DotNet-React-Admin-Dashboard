using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Features.Authentication.DTOs;

/// <summary>
/// Public self-registration. There is intentionally no role field: new accounts
/// always receive the Staff role, and unknown JSON properties (for example
/// <c>"roles"</c>) are ignored.
/// </summary>
public sealed record RegisterRequest
{
    [Required]
    [StringLength(AuthValidation.NameMaxLength)]
    public string FirstName { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.NameMaxLength)]
    public string LastName { get; init; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(AuthValidation.EmailMaxLength)]
    public string Email { get; init; } = string.Empty;

    /// <summary>Must also satisfy the Identity password policy, which is checked when the account is created.</summary>
    [Required]
    [StringLength(AuthValidation.PasswordMaxLength, MinimumLength = AuthValidation.PasswordMinLength)]
    [DataType(DataType.Password)]
    public string Password { get; init; } = string.Empty;

    [Required]
    [Compare(nameof(Password), ErrorMessage = "The password and confirmation password do not match.")]
    [DataType(DataType.Password)]
    public string ConfirmPassword { get; init; } = string.Empty;
}
