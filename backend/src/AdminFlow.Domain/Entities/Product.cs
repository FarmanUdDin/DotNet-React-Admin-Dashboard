using AdminFlow.Domain.Common;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// An item that can be sold. Its current <see cref="Price"/> is copied into each
/// <see cref="OrderItem"/> at purchase time.
/// </summary>
public sealed class Product : AuditableEntity
{
    private Product()
    {
        // Required by EF Core.
    }

    public Product(
        string name,
        string sku,
        decimal price,
        int stockQuantity,
        Guid categoryId,
        string? description = null)
    {
        UpdateDetails(name, sku, description);
        ChangePrice(price);
        ArgumentOutOfRangeException.ThrowIfNegative(stockQuantity);
        ChangeCategory(categoryId);

        StockQuantity = stockQuantity;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Stock-keeping unit. Stored trimmed and upper-cased; unique across products.</summary>
    public string Sku { get; private set; } = string.Empty;

    public decimal Price { get; private set; }

    public int StockQuantity { get; private set; }

    public bool IsActive { get; private set; }

    public Guid CategoryId { get; private set; }

    public Category? Category { get; private set; }

    public void UpdateDetails(string name, string sku, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);

        Name = name.Trim();
        Sku = sku.Trim().ToUpperInvariant();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    /// <summary>
    /// Changes the current selling price. Existing order items keep the price they were bought at.
    /// </summary>
    public void ChangePrice(decimal price)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(price);

        if (decimal.Round(price, 2) != price)
        {
            throw new ArgumentException("Prices are stored with two decimal places.", nameof(price));
        }

        Price = price;
    }

    public void ChangeCategory(Guid categoryId)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("A product must belong to a category.", nameof(categoryId));
        }

        CategoryId = categoryId;
    }

    public void AddStock(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        StockQuantity += quantity;
    }

    public void RemoveStock(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (quantity > StockQuantity)
        {
            throw new DomainException(
                $"Cannot remove {quantity} units of '{Sku}'; only {StockQuantity} in stock.");
        }

        StockQuantity -= quantity;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
