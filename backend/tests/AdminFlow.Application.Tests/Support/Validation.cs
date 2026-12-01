using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Tests.Support;

/// <summary>
/// Runs the same DataAnnotations validation that ASP.NET Core model binding applies to request
/// DTOs (all properties, then <see cref="IValidatableObject"/>), and returns the failing members.
/// </summary>
internal static class Validation
{
    public static IReadOnlyList<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    public static IReadOnlyList<string> InvalidMembers(object model) =>
        Validate(model).SelectMany(r => r.MemberNames).Distinct().ToList();

    public static void AssertValid(object model)
    {
        var errors = Validate(model);
        Assert.True(errors.Count == 0, string.Join(" | ", errors.Select(e => e.ErrorMessage)));
    }

    public static void AssertInvalid(object model, string member) =>
        Assert.Contains(member, InvalidMembers(model));
}
