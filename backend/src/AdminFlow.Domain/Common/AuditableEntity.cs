namespace AdminFlow.Domain.Common;

/// <summary>
/// Entity with UTC creation and last-modification timestamps.
/// </summary>
/// <remarks>
/// Both values are populated centrally by the persistence layer when changes are
/// saved; domain code never sets them directly.
/// </remarks>
public abstract class AuditableEntity : BaseEntity
{
    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }
}
