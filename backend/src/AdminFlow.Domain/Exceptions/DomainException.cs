namespace AdminFlow.Domain.Exceptions;

/// <summary>
/// Raised when an operation would violate a business rule of the domain model.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
