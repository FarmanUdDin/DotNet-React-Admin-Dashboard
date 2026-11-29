using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// Groups related products.
/// </summary>
public sealed class Category : AuditableEntity
{
    private readonly List<Product> _products = [];

    private Category()
    {
        // Required by EF Core.
    }

    public Category(string name, string? description = null)
    {
        UpdateDetails(name, description);
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<Product> Products => _products.AsReadOnly();

    public void UpdateDetails(string name, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
