using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Features.Authentication.DTOs;

public sealed record ChangePasswordRequest
{
    [Required]
    [StringLength(AuthValidation.PasswordMaxLength)]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.PasswordMaxLength, MinimumLength = AuthValidation.PasswordMinLength)]
    [DataType(DataType.Password)]
    public string NewPassword { get; init; } = string.Empty;

    [Required]
    [Compare(nameof(NewPassword), ErrorMessage = "The new password and confirmation password do not match.")]
    [DataType(DataType.Password)]
    public string ConfirmNewPassword { get; init; } = string.Empty;
}
