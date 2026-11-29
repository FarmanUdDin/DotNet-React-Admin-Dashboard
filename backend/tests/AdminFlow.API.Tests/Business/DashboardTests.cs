using System.Net;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Dashboard;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Business;

/// <summary>
/// Builds a small, fully known data set on fixed UTC dates and checks every dashboard figure.
/// Runs on SQLite here and, through <see cref="SqlServerDashboardTests"/>, on SQL Server.
/// </summary>
public abstract class DashboardScenario<TFactory>(TFactory factory) : IClassFixture<TFactory>, IAsyncLifetime
    where TFactory : AdminFlowApiFactory
{
    // 2026-03-02 and 2026-03-09 are Mondays; 2026-04-15 is a Wednesday.
    protected static readonly DateTimeOffset Mar02 = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset Mar04 = new(2026, 3, 4, 23, 30, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset Mar09 = new(2026, 3, 9, 0, 15, 0, TimeSpan.Zero);
    protected static readonly DateTimeOffset Apr15 = new(2026, 4, 15, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The data set is created once per factory (xUnit creates a test-class instance per test).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<object, Lazy<Task>> Seeded = new();

    protected TFactory Factory { get; } = factory;

    protected BusinessApi Api { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Api = await BusinessApi.SignInAdminAsync(Factory);
        await Seeded.GetOrAdd(Factory, _ => new Lazy<Task>(SeedAsync)).Value;
    }

    private async Task SeedAsync()
    {
        // Tokens first (validated against the real clock), then move the clock to place orders on given days.
        var customer = await Api.CreateCustomerAsync("Dashboard");
        var widget = (await Api.CreateProductAsync(price: 10m, stock: 1000, name: "Widget", sku: "DASH-WIDGET")).Id;
        var gadget = (await Api.CreateProductAsync(price: 25m, stock: 1000, name: "Gadget", sku: "DASH-GADGET")).Id;
        var (Widget, Gadget) = (widget, gadget);

        try
        {
            // Mar 02: Delivered, 3 widgets = 30 + 3.00 tax = 33.00
            Factory.Clock.Set(Mar02);
            var o1 = await Api.CreateOrderAsync(customer.Id, (Widget, 3));
            await Api.AdvanceAsync(o1.Id, "Confirmed", "Processing", "Shipped", "Delivered");

            // Mar 04: Confirmed, 2 gadgets = 50 + 5.00 = 55.00
            Factory.Clock.Set(Mar04);
            var o2 = await Api.CreateOrderAsync(customer.Id, (Gadget, 2));
            await Api.AdvanceAsync(o2.Id, "Confirmed");

            // Mar 04: Cancelled, 10 gadgets — never revenue
            var o3 = await Api.CreateOrderAsync(customer.Id, (Gadget, 10));
            await Api.AdvanceAsync(o3.Id, "Cancelled");

            // Mar 09: Pending, 1 widget — not revenue yet
            Factory.Clock.Set(Mar09);
            await Api.CreateOrderAsync(customer.Id, (Widget, 1));

            // Apr 15: Shipped, 1 widget + 1 gadget = 35 + 3.50 = 38.50
            Factory.Clock.Set(Apr15);
            var o5 = await Api.CreateOrderAsync(customer.Id, (Widget, 1), (Gadget, 1));
            await Api.AdvanceAsync(o5.Id, "Confirmed", "Processing", "Shipped");
        }
        finally
        {
            Factory.Clock.Set(DateTimeOffset.UtcNow);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Summary_counts_revenue_only_for_confirmed_and_later_orders()
    {
        var summary = await Api.GetJsonAsync<DashboardSummaryResponse>("/api/v1/dashboard/summary");

        Assert.Equal(33.00m + 55.00m + 38.50m, summary.TotalRevenue);
        Assert.Equal(5, summary.TotalOrders);
        Assert.Equal(1, summary.PendingOrders);
        Assert.Equal(1, summary.CompletedOrders);
        Assert.Equal(1, summary.CancelledOrders);
        Assert.Equal(1, summary.TotalCustomers);
        Assert.Equal(2, summary.TotalProducts);
    }

    [Fact]
    public async Task Sales_overview_by_day_fills_every_day_and_excludes_cancelled_and_pending()
    {
        var overview = await Api.GetJsonAsync<SalesOverviewResponse>(
            "/api/v1/dashboard/sales-overview?from=2026-03-01&to=2026-03-10&groupBy=day");

        Assert.Equal(10, overview.Periods.Count);
        Assert.Equal(new DateOnly(2026, 3, 1), overview.Periods[0].PeriodStart);
        Assert.Equal(33.00m, Period(overview, 2026, 3, 2).Revenue);
        Assert.Equal(55.00m, Period(overview, 2026, 3, 4).Revenue);  // cancelled order on the same day excluded
        Assert.Equal(1, Period(overview, 2026, 3, 4).OrderCount);
        Assert.Equal(0m, Period(overview, 2026, 3, 9).Revenue);      // pending
        Assert.Equal(88.00m, overview.TotalRevenue);
        Assert.Equal(2, overview.TotalOrders);
    }

    [Fact]
    public async Task Sales_overview_by_week_uses_monday_weeks_clipped_to_the_range()
    {
        var overview = await Api.GetJsonAsync<SalesOverviewResponse>(
            "/api/v1/dashboard/sales-overview?from=2026-03-01&to=2026-03-15&groupBy=week");

        // Sun Mar 1 (partial week of Feb 23), Mar 2–8, Mar 9–15
        Assert.Equal(3, overview.Periods.Count);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 1)), (overview.Periods[0].PeriodStart, overview.Periods[0].PeriodEnd));
        Assert.Equal(new DateOnly(2026, 3, 2), overview.Periods[1].PeriodStart);
        Assert.Equal(new DateOnly(2026, 3, 8), overview.Periods[1].PeriodEnd);
        Assert.Equal(88.00m, overview.Periods[1].Revenue);
        Assert.Equal(2, overview.Periods[1].OrderCount);
        Assert.Equal(0m, overview.Periods[2].Revenue);
    }

    [Fact]
    public async Task Sales_overview_by_month()
    {
        var overview = await Api.GetJsonAsync<SalesOverviewResponse>(
            "/api/v1/dashboard/sales-overview?from=2026-03-01&to=2026-04-30&groupBy=month");

        Assert.Equal(2, overview.Periods.Count);
        Assert.Equal(88.00m, overview.Periods[0].Revenue);
        Assert.Equal(new DateOnly(2026, 3, 31), overview.Periods[0].PeriodEnd);
        Assert.Equal(38.50m, overview.Periods[1].Revenue);
        Assert.Equal(126.50m, overview.TotalRevenue);
    }

    [Theory]
    [InlineData("from=2026-03-10&to=2026-03-01")]
    [InlineData("from=2020-01-01&to=2026-01-01")]
    [InlineData("to=2026-01-01")]
    [InlineData("from=2026-01-01&to=2026-01-31&groupBy=year")]
    public async Task Invalid_sales_overview_ranges_return_400(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Api.GetAsync($"/api/v1/dashboard/sales-overview?{query}")).StatusCode);
    }

    [Fact]
    public async Task Recent_orders_are_newest_first_and_bounded()
    {
        var recent = await Api.GetJsonAsync<List<RecentOrderResponse>>("/api/v1/dashboard/recent-orders?limit=2");

        Assert.Equal(2, recent.Count);
        Assert.Equal(Apr15.UtcDateTime, recent[0].OrderDate);
        Assert.Equal(OrderStatus.Shipped, recent[0].Status);
        Assert.Equal(38.50m, recent[0].TotalAmount);
        Assert.Equal("Test Dashboard", recent[0].CustomerName);
        Assert.Equal(Mar09.UtcDateTime, recent[1].OrderDate);

        Assert.Equal(HttpStatusCode.BadRequest, (await Api.GetAsync("/api/v1/dashboard/recent-orders?limit=51")).StatusCode);
    }

    [Fact]
    public async Task Top_products_exclude_cancelled_and_pending_orders()
    {
        var top = await Api.GetJsonAsync<List<TopProductResponse>>("/api/v1/dashboard/top-products");

        // Gadget: 2 (Mar 4) + 1 (Apr 15) = 3 units, 75.00; the 10 cancelled gadgets are excluded.
        // Widget: 3 (Mar 2) + 1 (Apr 15) = 4 units, 40.00; the pending widget is excluded.
        Assert.Equal(2, top.Count);
        Assert.Equal(("DASH-GADGET", 3, 75.00m), (top[0].Sku, top[0].QuantitySold, top[0].Revenue));
        Assert.Equal(("DASH-WIDGET", 4, 40.00m), (top[1].Sku, top[1].QuantitySold, top[1].Revenue));

        var byQuantity = await Api.GetJsonAsync<List<TopProductResponse>>("/api/v1/dashboard/top-products?rankBy=quantity&limit=1");
        Assert.Equal("DASH-WIDGET", Assert.Single(byQuantity).Sku);

        var april = await Api.GetJsonAsync<List<TopProductResponse>>("/api/v1/dashboard/top-products?from=2026-04-01&to=2026-04-30");
        Assert.All(april, p => Assert.Equal(1, p.QuantitySold));
    }

    [Fact]
    public async Task Staff_can_view_the_dashboard()
    {
        var staff = await BusinessApi.SignInAsync(Factory, RoleNames.Staff);

        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/v1/dashboard/summary")).StatusCode);
    }

    private static SalesPeriodResponse Period(SalesOverviewResponse overview, int year, int month, int day) =>
        overview.Periods.Single(p => p.PeriodStart == new DateOnly(year, month, day));
}

public sealed class DashboardTests(AdminFlowApiFactory factory) : DashboardScenario<AdminFlowApiFactory>(factory);
