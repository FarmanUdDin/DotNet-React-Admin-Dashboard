using System.ComponentModel.DataAnnotations;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Domain.Enums;

namespace AdminFlow.Application.Features.Orders;

/// <summary>
/// <c>GET /api/v1/orders</c>: search by order number or customer name/email; filter by status,
/// customer and an inclusive UTC order-date range.
/// </summary>
public sealed record OrderListQuery : PagedQuery, IValidatableObject
{
    [AllowedSortFields("orderDate", "orderNumber", "totalAmount", "status")]
    public string? SortBy { get; init; }

    [EnumDataType(typeof(OrderStatus))]
    public OrderStatus? Status { get; init; }

    public Guid? CustomerId { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is not null && To is not null && From > To)
        {
            yield return new ValidationResult("'from' must not be after 'to'.", [nameof(From)]);
        }
    }
}

public sealed record OrderSummaryResponse(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    DateTime OrderDate,
    OrderStatus Status,
    int ItemCount,
    decimal TotalAmount);

public sealed record OrderItemResponse(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Sku,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record OrderCustomerResponse(Guid Id, string FirstName, string LastName, string Email);

public sealed record OrderDetailsResponse(
    Guid Id,
    string OrderNumber,
    OrderCustomerResponse Customer,
    DateTime OrderDate,
    OrderStatus Status,
    IReadOnlyList<OrderStatus> AllowedTransitions,
    decimal Subtotal,
    decimal Tax,
    decimal TotalAmount,
    string? Notes,
    IReadOnlyList<OrderItemResponse> Items,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// A new order. Only product ids and quantities are accepted: unit prices, line totals, tax
/// and totals are always calculated by the server from current product prices.
/// </summary>
public sealed record CreateOrderRequest
{
    [Required]
    public Guid? CustomerId { get; init; }

    [StringLength(1000)]
    public string? Notes { get; init; }

    [Required]
    [MinLength(1, ErrorMessage = "An order needs at least one item.")]
    [MaxLength(100, ErrorMessage = "An order can have at most 100 items.")]
    public IReadOnlyList<CreateOrderItemRequest> Items { get; init; } = [];
}

public sealed record CreateOrderItemRequest
{
    [Required]
    public Guid? ProductId { get; init; }

    [Required]
    [Range(1, 10_000)]
    public int? Quantity { get; init; }
}

public sealed record UpdateOrderStatusRequest
{
    [Required]
    [EnumDataType(typeof(OrderStatus))]
    public OrderStatus? Status { get; init; }
}

/// <summary>Order pricing settings, bound from the <c>Orders</c> configuration section.</summary>
public sealed class OrderSettings
{
    public const string SectionName = "Orders";

    /// <summary>Single flat tax rate applied to the order subtotal, as a fraction (0.10 = 10 %).</summary>
    [Range(typeof(decimal), "0", "1")]
    public decimal TaxRate { get; set; } = 0.10m;
}

public interface IOrderService
{
    Task<PagedResult<OrderSummaryResponse>> ListAsync(OrderListQuery query, CancellationToken cancellationToken);

    Task<Result<OrderDetailsResponse>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<OrderItemResponse>>> GetItemsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Validates, prices, reserves stock and saves the order atomically.</summary>
    Task<Result<OrderDetailsResponse>> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken);

    /// <summary>Applies a permitted status transition; cancellation restores stock exactly once.</summary>
    Task<Result<OrderDetailsResponse>> ChangeStatusAsync(Guid id, OrderStatus newStatus, CancellationToken cancellationToken);
}

public static class OrderErrors
{
    public static readonly Error NotFound = Common.CommonErrors.NotFound("Order");

    public static readonly Error CustomerInvalid = Common.CommonErrors.Validation(
        "CustomerId", "The customer does not exist or is inactive.");

    public static Error ProductsInvalid(IEnumerable<Guid> productIds) => Common.CommonErrors.Validation(
        "Items", $"These products do not exist or are inactive: {string.Join(", ", productIds)}.");

    public static Error InsufficientStock(string sku, int requested, int available) => new(
        "order.insufficient_stock",
        $"Insufficient stock for '{sku}': requested {requested}, available {available}.",
        ErrorType.Conflict);

    public static Error InvalidTransition(OrderStatus from, OrderStatus to, IReadOnlyList<OrderStatus> allowed) => new(
        "order.invalid_status_transition",
        allowed.Count == 0
            ? $"The order is {from} and can no longer change status."
            : $"An order cannot change from {from} to {to}. Allowed: {string.Join(", ", allowed)}.",
        ErrorType.Conflict);

    /// <summary>The order total would not fit the <c>decimal(18,2)</c> money columns.</summary>
    public static readonly Error TotalOutOfRange = Error.Validation(
        "order.total_out_of_range",
        "The order total is too large. Reduce the quantities or split the order.",
        new Dictionary<string, string[]> { ["Items"] = ["The order total is too large. Reduce the quantities or split the order."] });

    public static readonly Error ConcurrentStatusChange = new(
        "order.concurrent_status_change",
        "The order status was changed by another request. Reload the order and try again.",
        ErrorType.Conflict);
}
