using System.ComponentModel.DataAnnotations;
using AdminFlow.Domain.Enums;

namespace AdminFlow.Application.Features.Dashboard;

/// <summary>
/// Headline numbers. <see cref="TotalRevenue"/> is the sum of <c>TotalAmount</c> over
/// orders in the revenue statuses (Confirmed, Processing, Shipped, Delivered). Pending and
/// cancelled orders are never counted as revenue. "Completed" means Delivered.
/// </summary>
public sealed record DashboardSummaryResponse(
    decimal TotalRevenue,
    int TotalOrders,
    int PendingOrders,
    int CompletedOrders,
    int CancelledOrders,
    int TotalCustomers,
    int ActiveCustomers,
    int TotalProducts,
    int ActiveProducts);

public enum SalesGrouping
{
    Day,
    Week,
    Month
}

/// <summary>
/// <c>GET /api/v1/dashboard/sales-overview?from=2026-01-01&amp;to=2026-01-31&amp;groupBy=day</c>.
/// Dates are UTC calendar days and both ends are inclusive. Weeks start on Monday (ISO 8601).
/// </summary>
public sealed record SalesOverviewQuery : IValidatableObject
{
    public const int MaxRangeDays = 731;

    [Required]
    public DateOnly? From { get; init; }

    [Required]
    public DateOnly? To { get; init; }

    [EnumDataType(typeof(SalesGrouping))]
    public SalesGrouping GroupBy { get; init; } = SalesGrouping.Day;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is null || To is null)
        {
            yield break;
        }

        if (From > To)
        {
            yield return new ValidationResult("'from' must not be after 'to'.", [nameof(From)]);
        }
        else if (To.Value.DayNumber - From.Value.DayNumber + 1 > MaxRangeDays)
        {
            yield return new ValidationResult($"The date range may span at most {MaxRangeDays} days.", [nameof(To)]);
        }
    }
}

/// <summary>One period of the sales overview. <see cref="PeriodStart"/> is the first day of the day, week or month.</summary>
public sealed record SalesPeriodResponse(DateOnly PeriodStart, DateOnly PeriodEnd, decimal Revenue, int OrderCount);

public sealed record SalesOverviewResponse(
    DateOnly From,
    DateOnly To,
    SalesGrouping GroupBy,
    decimal TotalRevenue,
    int TotalOrders,
    IReadOnlyList<SalesPeriodResponse> Periods);

public sealed record RecentOrdersQuery
{
    [Range(1, 50)]
    public int Limit { get; init; } = 5;
}

public sealed record RecentOrderResponse(
    Guid OrderId,
    string OrderNumber,
    string CustomerName,
    decimal TotalAmount,
    OrderStatus Status,
    DateTime OrderDate);

public sealed record TopProductsQuery : IValidatableObject
{
    [Range(1, 50)]
    public int Limit { get; init; } = 5;

    /// <summary>Rank by <c>revenue</c> (default) or <c>quantity</c>.</summary>
    [AllowedValues("revenue", "quantity", null)]
    public string? RankBy { get; init; }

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

public sealed record TopProductResponse(Guid ProductId, string ProductName, string Sku, int QuantitySold, decimal Revenue);

public interface IDashboardService
{
    Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken);

    Task<SalesOverviewResponse> GetSalesOverviewAsync(SalesOverviewQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecentOrderResponse>> GetRecentOrdersAsync(RecentOrdersQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<TopProductResponse>> GetTopProductsAsync(TopProductsQuery query, CancellationToken cancellationToken);
}
