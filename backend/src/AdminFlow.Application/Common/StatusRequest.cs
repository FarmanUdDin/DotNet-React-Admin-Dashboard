using System.ComponentModel.DataAnnotations;

namespace AdminFlow.Application.Common;

/// <summary>Body of the <c>PATCH .../{id}/status</c> endpoints that activate or deactivate a record.</summary>
public sealed record UpdateStatusRequest
{
    [Required]
    public bool? IsActive { get; init; }
}

/// <summary>Generic "not found" and "conflict" errors shared by the business features.</summary>
public static class CommonErrors
{
    public static Results.Error NotFound(string resource) =>
        new($"{resource.ToLowerInvariant()}.not_found", $"The {resource.ToLowerInvariant()} was not found.", Results.ErrorType.NotFound);

    public static Results.Error Validation(string field, string message) =>
        Results.Error.Validation("validation_failed", message, new Dictionary<string, string[]> { [field] = [message] });

    public static readonly Results.Error ConcurrencyConflict = new(
        "concurrency_conflict",
        "The record was changed by another request. Reload it and try again.",
        Results.ErrorType.Conflict);
}
