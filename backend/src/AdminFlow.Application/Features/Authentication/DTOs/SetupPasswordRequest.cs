using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Features.Authentication.DTOs;

/// <summary>
/// Completes an administrator invitation: the user proves possession of the single-use
/// setup token and chooses their own password.
/// </summary>
public sealed record SetupPasswordRequest
{
    [Required]
    [EmailAddress]
    [StringLength(AuthValidation.EmailMaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required]
    [StringLength(2048)]
    public string Token { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.PasswordMaxLength, MinimumLength = AuthValidation.PasswordMinLength)]
    [DataType(DataType.Password)]
    public string NewPassword { get; init; } = string.Empty;

    [Required]
    [Compare(nameof(NewPassword), ErrorMessage = "The new password and confirmation password do not match.")]
    [DataType(DataType.Password)]
    public string ConfirmNewPassword { get; init; } = string.Empty;
}
