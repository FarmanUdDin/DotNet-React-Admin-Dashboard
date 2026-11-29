namespace AdminFlow.Domain.Common;

/// <summary>
/// Base type for all domain entities identified by a <see cref="Guid"/>.
/// </summary>
/// <remarks>
/// The identifier is assigned by the persistence layer when the entity is first
/// tracked (EF Core generates SQL Server-friendly sequential GUIDs), so it is
/// <see cref="Guid.Empty"/> until the entity has been added to a context.
/// </remarks>
public abstract class BaseEntity
{
    public Guid Id { get; protected set; }
}
