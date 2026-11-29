using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Common.Pagination;

/// <summary>
/// Common list parameters: <c>?page=1&amp;pageSize=10&amp;search=...&amp;sortBy=...&amp;sortDirection=asc</c>.
/// Each list query declares its own <c>SortBy</c> with an <see cref="AllowedSortFieldsAttribute"/>
/// whitelist, so client input never reaches SQL as text.
/// </summary>
public abstract record PagedQuery
{
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    [Range(1, 1_000_000)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = DefaultPageSize;

    /// <summary>Case-insensitive "contains" search over the fields documented for each endpoint.</summary>
    [StringLength(100)]
    public string? Search { get; init; }

    [AllowedValues("asc", "desc", "ASC", "DESC", "Asc", "Desc", null)]
    public string? SortDirection { get; init; }

    public bool IsDescending => string.Equals(SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

    /// <summary>The trimmed search term, or null when empty.</summary>
    public string? SearchTerm => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();
}

/// <summary>Validates <c>sortBy</c> against a fixed, case-insensitive whitelist.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AllowedSortFieldsAttribute(params string[] fields) : ValidationAttribute
{
    public IReadOnlyList<string> Fields { get; } = fields;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null || (value is string s && Fields.Contains(s, StringComparer.OrdinalIgnoreCase)))
        {
            return ValidationResult.Success;
        }

        return new ValidationResult(
            $"The {validationContext.DisplayName} field must be one of: {string.Join(", ", Fields)}.",
            [validationContext.MemberName ?? validationContext.DisplayName]);
    }
}
