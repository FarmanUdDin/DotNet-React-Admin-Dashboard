using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Tests.Entities;

public sealed class ProductTests
{
    private static readonly Guid CategoryId = Guid.NewGuid();

    [Fact]
    public void Product_is_initialised_with_normalised_sku()
    {
        var product = new Product(" Keyboard ", " kb-001 ", 49.99m, 10, CategoryId);

        Assert.Equal("Keyboard", product.Name);
        Assert.Equal("KB-001", product.Sku);
        Assert.Equal(49.99m, product.Price);
        Assert.Equal(10, product.StockQuantity);
        Assert.Equal(CategoryId, product.CategoryId);
        Assert.True(product.IsActive);
    }

    [Fact]
    public void Product_rejects_invalid_state()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Product("Keyboard", "KB-001", -1m, 0, CategoryId));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Product("Keyboard", "KB-001", 1m, -1, CategoryId));
        Assert.ThrowsAny<ArgumentException>(() => new Product("Keyboard", " ", 1m, 0, CategoryId));
        Assert.ThrowsAny<ArgumentException>(() => new Product("Keyboard", "KB-001", 1m, 0, Guid.Empty));
        Assert.ThrowsAny<ArgumentException>(() => new Product("Keyboard", "KB-001", 1.005m, 0, CategoryId));
    }

    [Fact]
    public void Stock_cannot_become_negative()
    {
        var product = new Product("Keyboard", "KB-001", 49.99m, 2, CategoryId);

        product.AddStock(3);
        product.RemoveStock(5);
        Assert.Equal(0, product.StockQuantity);

        Assert.Throws<DomainException>(() => product.RemoveStock(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => product.AddStock(0));
    }
}
