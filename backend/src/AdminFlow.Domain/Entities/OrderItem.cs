using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A line on an <see cref="Order"/>. <see cref="UnitPrice"/> is a snapshot of the
/// product price at purchase time and never follows later price changes.
/// </summary>
public sealed class OrderItem : BaseEntity
{
    private OrderItem()
    {
        // Required by EF Core.
    }

    internal OrderItem(Order order, Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(product);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        Order = order;
        OrderId = order.Id;
        Product = product;
        ProductId = product.Id;
        UnitPrice = product.Price;
        Quantity = quantity;
        LineTotal = UnitPrice * Quantity;
    }

    public Guid OrderId { get; private set; }

    public Order? Order { get; private set; }

    public Guid ProductId { get; private set; }

    public Product? Product { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal LineTotal { get; private set; }

    internal void IncreaseQuantity(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        Quantity += quantity;
        LineTotal = UnitPrice * Quantity;
    }
}
