using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Common.Validation;

/// <summary>
/// A non-negative amount that fits <c>decimal(18,2)</c>: at most two decimal places and
/// at most 16 integer digits.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class MoneyAttribute : ValidationAttribute
{
    public const decimal MaxValue = 9_999_999_999_999_999.99m;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null)
        {
            return ValidationResult.Success;
        }

        if (value is not decimal amount)
        {
            return Fail(validationContext, "must be a decimal amount");
        }

        if (amount < 0)
        {
            return Fail(validationContext, "must not be negative");
        }

        if (amount > MaxValue)
        {
            return Fail(validationContext, "is too large");
        }

        return decimal.Round(amount, 2) == amount
            ? ValidationResult.Success
            : Fail(validationContext, "must have at most two decimal places");
    }

    private static ValidationResult Fail(ValidationContext context, string reason) =>
        new($"The {context.DisplayName} field {reason}.", [context.MemberName ?? context.DisplayName]);
}
