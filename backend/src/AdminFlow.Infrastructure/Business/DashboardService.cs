using System.Linq.Expressions;
using AdminFlow.Application.Features.Dashboard;
using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Business;

/// <summary>
/// Dashboard analytics. Every aggregate (COUNT, SUM, GROUP BY) runs in SQL Server; only the
/// already-aggregated daily rows of the sales overview (at most 731) are rolled up into weeks or
/// months in memory.
/// </summary>
internal sealed class DashboardService(ApplicationDbContext dbContext) : IDashboardService
{
    /// <summary>Revenue statuses: Confirmed, Processing, Shipped, Delivered (see <see cref="Order.RevenueStatuses"/>).</summary>
    private static readonly Expression<Func<Order, bool>> IsRevenueOrder = o =>
        o.Status == OrderStatus.Confirmed
        || o.Status == OrderStatus.Processing
        || o.Status == OrderStatus.Shipped
        || o.Status == OrderStatus.Delivered;

    public async Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken)
    {
        var orders = await dbContext.Orders.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Pending = g.Count(o => o.Status == OrderStatus.Pending),
                Completed = g.Count(o => o.Status == OrderStatus.Delivered),
                Cancelled = g.Count(o => o.Status == OrderStatus.Cancelled),
                Revenue = g.Sum(o =>
                    o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Processing
                    || o.Status == OrderStatus.Shipped || o.Status == OrderStatus.Delivered
                        ? o.TotalAmount
                        : 0m)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var customers = await dbContext.Customers.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Active = g.Count(c => c.IsActive) })
            .SingleOrDefaultAsync(cancellationToken);

        var products = await dbContext.Products.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Active = g.Count(p => p.IsActive) })
            .SingleOrDefaultAsync(cancellationToken);

        return new DashboardSummaryResponse(
            TotalRevenue: orders?.Revenue ?? 0m,
            TotalOrders: orders?.Total ?? 0,
            PendingOrders: orders?.Pending ?? 0,
            CompletedOrders: orders?.Completed ?? 0,
            CancelledOrders: orders?.Cancelled ?? 0,
            TotalCustomers: customers?.Total ?? 0,
            ActiveCustomers: customers?.Active ?? 0,
            TotalProducts: products?.Total ?? 0,
            ActiveProducts: products?.Active ?? 0);
    }

    public async Task<SalesOverviewResponse> GetSalesOverviewAsync(SalesOverviewQuery query, CancellationToken cancellationToken)
    {
        var from = query.From!.Value;
        var to = query.To!.Value;
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endExclusive = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        // GROUP BY CAST(OrderDate AS date) in the database.
        var daily = await dbContext.Orders.AsNoTracking()
            .Where(IsRevenueOrder)
            .Where(o => o.OrderDate >= start && o.OrderDate < endExclusive)
            .GroupBy(o => o.OrderDate.Date)
            .Select(g => new { Day = g.Key, Revenue = g.Sum(o => o.TotalAmount), Orders = g.Count() })
            .ToListAsync(cancellationToken);

        var byDay = daily.ToDictionary(d => DateOnly.FromDateTime(d.Day), d => (d.Revenue, d.Orders));

        var periods = new List<SalesPeriodResponse>();
        for (var periodStart = PeriodStart(from, query.GroupBy); periodStart <= to; periodStart = NextPeriod(periodStart, query.GroupBy))
        {
            // The first and last periods are clipped to the requested range.
            var clippedStart = periodStart < from ? from : periodStart;
            var periodEnd = NextPeriod(periodStart, query.GroupBy).AddDays(-1);
            var clippedEnd = periodEnd > to ? to : periodEnd;

            decimal revenue = 0;
            var orders = 0;
            for (var day = clippedStart; day <= clippedEnd; day = day.AddDays(1))
            {
                if (byDay.TryGetValue(day, out var totals))
                {
                    revenue += totals.Revenue;
                    orders += totals.Orders;
                }
            }

            periods.Add(new SalesPeriodResponse(clippedStart, clippedEnd, revenue, orders));
        }

        return new SalesOverviewResponse(
            from, to, query.GroupBy,
            periods.Sum(p => p.Revenue), periods.Sum(p => p.OrderCount), periods);
    }

    public async Task<IReadOnlyList<RecentOrderResponse>> GetRecentOrdersAsync(RecentOrdersQuery query, CancellationToken cancellationToken) =>
        await dbContext.Orders.AsNoTracking()
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.Id)
            .Take(query.Limit)
            .Select(o => new RecentOrderResponse(
                o.Id, o.OrderNumber, o.Customer!.FirstName + " " + o.Customer.LastName,
                o.TotalAmount, o.Status, o.OrderDate))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TopProductResponse>> GetTopProductsAsync(TopProductsQuery query, CancellationToken cancellationToken)
    {
        var items = dbContext.OrderItems.AsNoTracking()
            .Where(i => i.Order!.Status == OrderStatus.Confirmed
                || i.Order.Status == OrderStatus.Processing
                || i.Order.Status == OrderStatus.Shipped
                || i.Order.Status == OrderStatus.Delivered);

        if (query.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            items = items.Where(i => i.Order!.OrderDate >= start);
        }

        if (query.To is { } to)
        {
            var endExclusive = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            items = items.Where(i => i.Order!.OrderDate < endExclusive);
        }

        // GROUP BY, SUM, ORDER BY and TOP all run in the database; only the final rows are mapped.
        var grouped = items
            .GroupBy(i => new { i.ProductId, i.Product!.Name, i.Product.Sku })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.Name,
                g.Key.Sku,
                Quantity = g.Sum(i => i.Quantity),
                Revenue = g.Sum(i => i.LineTotal)
            });

        var ranked = string.Equals(query.RankBy, "quantity", StringComparison.OrdinalIgnoreCase)
            ? grouped.OrderByDescending(p => p.Quantity).ThenByDescending(p => p.Revenue)
            : grouped.OrderByDescending(p => p.Revenue).ThenByDescending(p => p.Quantity);

        var rows = await ranked.ThenBy(p => p.Sku).Take(query.Limit).ToListAsync(cancellationToken);

        return [.. rows.Select(r => new TopProductResponse(r.ProductId, r.Name, r.Sku, r.Quantity, r.Revenue))];
    }

    private static DateOnly PeriodStart(DateOnly day, SalesGrouping grouping) => grouping switch
    {
        SalesGrouping.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), // Monday (ISO 8601)
        SalesGrouping.Month => new DateOnly(day.Year, day.Month, 1),
        _ => day
    };

    private static DateOnly NextPeriod(DateOnly periodStart, SalesGrouping grouping) => grouping switch
    {
        SalesGrouping.Week => periodStart.AddDays(7),
        SalesGrouping.Month => periodStart.AddMonths(1),
        _ => periodStart.AddDays(1)
    };
}
