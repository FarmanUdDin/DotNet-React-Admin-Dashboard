namespace AdminFlow.Domain.Enums;

/// <summary>
/// Lifecycle state of an <see cref="Entities.Order"/>.
/// </summary>
/// <remarks>
/// Persisted as a string, so values may be reordered safely, but they must not be renamed
/// without a data migration.
/// </remarks>
public enum OrderStatus
{
    Pending = 0,
    Confirmed = 1,
    Processing = 2,
    Shipped = 3,
    Delivered = 4,
    Cancelled = 5
}
