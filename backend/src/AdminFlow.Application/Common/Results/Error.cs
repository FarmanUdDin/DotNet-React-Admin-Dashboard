namespace AdminFlow.Application.Common.Results;

/// <summary>
/// Category of an <see cref="Error"/>. The API maps each category to an HTTP status code.
/// </summary>
public enum ErrorType
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict
}

/// <summary>
/// An expected, client-facing failure. Messages must be safe to show to callers and must
/// never contain secrets, passwords, tokens or internal exception details.
/// </summary>
/// <param name="Code">Stable machine-readable code, e.g. <c>auth.invalid_credentials</c>.</param>
/// <param name="Message">Human-readable description.</param>
/// <param name="Type">Category used to choose the HTTP status code.</param>
/// <param name="ValidationErrors">Field-level messages for <see cref="ErrorType.Validation"/> errors.</param>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null)
{
    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]> errors) =>
        new(code, message, ErrorType.Validation, errors);
}
