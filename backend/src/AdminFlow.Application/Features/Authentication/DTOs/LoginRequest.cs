using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Features.Authentication.DTOs;

public sealed record LoginRequest
{
    [Required]
    [EmailAddress]
    [StringLength(AuthValidation.EmailMaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required]
    [StringLength(AuthValidation.PasswordMaxLength)]
    [DataType(DataType.Password)]
    public string Password { get; init; } = string.Empty;
}
