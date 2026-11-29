using AdminFlow.Domain.Common;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A customer order. Totals are derived from its items and are recalculated
/// whenever an item or the tax changes; clients never supply amounts.
/// </summary>
public sealed class Order : AuditableEntity
{
    /// <summary>
    /// The only permitted status changes. Cancellation is possible until the order ships;
    /// after that a return workflow (not implemented) would be required.
    /// </summary>
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Pending] = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.Processing, OrderStatus.Cancelled],
        [OrderStatus.Processing] = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped] = [OrderStatus.Delivered],
        [OrderStatus.Delivered] = [],
        [OrderStatus.Cancelled] = []
    };

    /// <summary>
    /// Statuses whose orders count as revenue: confirmed and later, never pending or cancelled.
    /// </summary>
    public static readonly IReadOnlyList<OrderStatus> RevenueStatuses =
        [OrderStatus.Confirmed, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered];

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

    /// <summary>Human-readable, unique order reference (e.g. ORD-20261129-7KQ2M9XA).</summary>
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

    public static IReadOnlyList<OrderStatus> AllowedTransitionsFrom(OrderStatus status) =>
        Transitions.TryGetValue(status, out var next) ? next : [];

    public IReadOnlyList<OrderStatus> AllowedTransitions => AllowedTransitionsFrom(Status);

    public bool CanTransitionTo(OrderStatus newStatus) => AllowedTransitions.Contains(newStatus);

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

    /// <summary>Sets an explicit tax amount.</summary>
    public void SetTax(decimal tax)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tax);
        EnsureEditable();

        Tax = tax;
        RecalculateTotals();
    }

    /// <summary>
    /// Calculates tax on the order subtotal: <c>round(Subtotal × rate, 2)</c>, rounding
    /// midpoints away from zero (commercial rounding). Tax is computed once per order,
    /// not per line, so it cannot drift from the subtotal.
    /// </summary>
    /// <param name="rate">A fraction between 0 and 1, e.g. 0.10 for 10 %.</param>
    public void ApplyTaxRate(decimal rate)
    {
        if (rate is < 0m or > 1m)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), rate, "The tax rate must be between 0 and 1.");
        }

        SetTax(Math.Round(Subtotal * rate, 2, MidpointRounding.AwayFromZero));
    }

    public void UpdateNotes(string? notes) =>
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    /// <summary>
    /// Moves the order along its lifecycle. Only the transitions in
    /// <see cref="AllowedTransitionsFrom"/> are allowed.
    /// </summary>
    /// <exception cref="DomainException">The transition is not allowed.</exception>
    public void ChangeStatus(OrderStatus newStatus)
    {
        if (!Enum.IsDefined(newStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(newStatus), newStatus, "Unknown order status.");
        }

        if (!CanTransitionTo(newStatus))
        {
            throw new DomainException($"Order '{OrderNumber}' cannot change from {Status} to {newStatus}.");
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
