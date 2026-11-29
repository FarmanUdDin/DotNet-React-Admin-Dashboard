using AdminFlow.Domain.Common;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A customer order. Totals are derived from its items and are recalculated
/// whenever an item or the tax amount changes.
/// </summary>
public sealed class Order : AuditableEntity
{
    private readonly List<OrderItem> _items = [];

    private Order()
    {
        // Required by EF Core.
    }

    public Order(string orderNumber, Guid customerId, DateTime orderDate, string? notes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderNumber);

        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("An order must belong to a customer.", nameof(customerId));
        }

        if (orderDate.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Order date must be expressed in UTC.", nameof(orderDate));
        }

        OrderNumber = orderNumber.Trim().ToUpperInvariant();
        CustomerId = customerId;
        OrderDate = orderDate;
        Status = OrderStatus.Pending;
        UpdateNotes(notes);
    }

    /// <summary>Human-readable, unique order reference (e.g. ORD-2026-000123).</summary>
    public string OrderNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public Customer? Customer { get; private set; }

    public DateTime OrderDate { get; private set; }

    public OrderStatus Status { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal Tax { get; private set; }

    public decimal TotalAmount { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

    /// <summary>
    /// Adds a product to the order at its current price. Adding the same product
    /// again increases the quantity of the existing line.
    /// </summary>
    public OrderItem AddItem(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);
        EnsureEditable();

        if (!product.IsActive)
        {
            throw new DomainException($"Product '{product.Sku}' is inactive and cannot be ordered.");
        }

        var existing = _items.Find(i => ReferenceEquals(i.Product, product)
            || (product.Id != Guid.Empty && i.ProductId == product.Id));

        OrderItem item;
        if (existing is not null && existing.UnitPrice == product.Price)
        {
            existing.IncreaseQuantity(quantity);
            item = existing;
        }
        else
        {
            item = new OrderItem(this, product, quantity);
            _items.Add(item);
        }

        RecalculateTotals();
        return item;
    }

    public void SetTax(decimal tax)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tax);
        EnsureEditable();

        Tax = tax;
        RecalculateTotals();
    }

    public void UpdateNotes(string? notes) =>
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    /// <summary>
    /// Moves the order to a new status. Delivered and cancelled orders are final.
    /// </summary>
    public void ChangeStatus(OrderStatus newStatus)
    {
        if (!Enum.IsDefined(newStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(newStatus), newStatus, "Unknown order status.");
        }

        if (Status is OrderStatus.Delivered or OrderStatus.Cancelled)
        {
            throw new DomainException($"Order '{OrderNumber}' is {Status} and can no longer change status.");
        }

        Status = newStatus;
    }

    private void EnsureEditable()
    {
        if (Status != OrderStatus.Pending)
        {
            throw new DomainException($"Order '{OrderNumber}' is {Status}; only pending orders can be edited.");
        }
    }

    private void RecalculateTotals()
    {
        Subtotal = _items.Sum(i => i.LineTotal);
        TotalAmount = Subtotal + Tax;
    }
}
