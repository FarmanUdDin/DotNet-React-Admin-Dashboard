using System.Net;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Users;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.SqlServer;

/// <summary>
/// Real concurrency against SQL Server: many requests run in parallel through the full API, each
/// with its own DbContext and connection. Skipped (not passed) when SQL Server is unavailable.
/// </summary>
public sealed class SqlServerConcurrencyTests(SqlServerApiFactory factory) : IClassFixture<SqlServerApiFactory>
{
    [SqlServerFact]
    public async Task Concurrent_orders_never_oversell()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(price: 9.99m, stock: 5);

        // 20 buyers race for 5 units.
        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => admin.PlaceOrderAsync(customer.Id, (product.Id, 1))));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(15, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0, await admin.StockOfAsync(product.Id));

        var orders = await admin.GetJsonAsync<PagedResult<OrderSummaryResponse>>($"/api/v1/customers/{customer.Id}/orders?pageSize=100");
        Assert.Equal(5, orders.TotalCount);
        Assert.Equal(5, orders.Items.Select(o => o.OrderNumber).Distinct().Count());
    }

    [SqlServerFact]
    public async Task Concurrent_multi_line_orders_keep_stock_consistent_without_deadlocks()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var a = await admin.CreateProductAsync(stock: 30);
        var b = await admin.CreateProductAsync(stock: 30);

        // Lines in opposite orders would deadlock if stock were locked in request order.
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => i % 2 == 0
            ? admin.PlaceOrderAsync(customer.Id, (a.Id, 2), (b.Id, 1))
            : admin.PlaceOrderAsync(customer.Id, (b.Id, 1), (a.Id, 2))));

        var created = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            $"Unexpected {(int)r.StatusCode}"));
        Assert.Equal(15, created); // product A (30 units, 2 per order) is the limit
        Assert.Equal(0, await admin.StockOfAsync(a.Id));
        Assert.Equal(30 - created, await admin.StockOfAsync(b.Id));
    }

    [SqlServerFact]
    public async Task Concurrent_cancellations_restore_stock_exactly_once()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(stock: 10);
        var order = await admin.CreateOrderAsync(customer.Id, (product.Id, 4));

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => admin.ChangeStatusAsync(order.Id, "Cancelled")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(10, await admin.StockOfAsync(product.Id));
    }

    [SqlServerFact]
    public async Task Concurrent_stock_adjustments_are_never_lost_and_never_go_negative()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var product = await admin.CreateProductAsync(stock: 10);

        var removals = Enumerable.Range(0, 25).Select(_ => admin.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = -1 }));
        var additions = Enumerable.Range(0, 5).Select(_ => admin.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = 2 }));
        var responses = await Task.WhenAll(removals.Concat(additions));

        var removed = responses.Take(25).Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Skip(25), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(10 + 5 * 2 - removed, await admin.StockOfAsync(product.Id));
        Assert.True(await admin.StockOfAsync(product.Id) >= 0);
    }

}

/// <summary>The dashboard scenario on SQL Server: proves the aggregations translate to and run in T-SQL.</summary>
public sealed class SqlServerDashboardFactory : SqlServerApiFactory;

public sealed class SqlServerDashboardTests(SqlServerDashboardFactory factory)
    : DashboardScenario<SqlServerDashboardFactory>(factory)
{
}

/// <summary>Uses its own database because it deactivates the seeded administrator.</summary>
public sealed class SqlServerAdminRaceFactory : SqlServerApiFactory;

public sealed class SqlServerAdminRaceTests(SqlServerAdminRaceFactory factory) : IClassFixture<SqlServerAdminRaceFactory>
{
    [SqlServerFact]
    public async Task Two_admins_demoting_each_other_at_once_cannot_remove_every_administrator()
    {
        // The seeded admin is deactivated so exactly two active admins remain.
        var first = await factory.CreateUserAsync(RoleNames.Admin);
        var second = await factory.CreateUserAsync(RoleNames.Admin);
        var firstApi = await BusinessApi.SignInAsync(factory, first);
        var secondApi = await BusinessApi.SignInAsync(factory, second);
        var seeded = (await firstApi.GetJsonAsync<PagedResult<UserDetailsResponse>>(
            $"/api/v1/users?search={AdminFlowApiFactory.AdminEmail}")).Items.Single();
        Assert.Equal(HttpStatusCode.OK, (await firstApi.PatchAsync($"/api/v1/users/{seeded.Id}/status", new { isActive = false })).StatusCode);

        var responses = await Task.WhenAll(
            firstApi.PutAsync($"/api/v1/users/{second.Id}/roles", new { roles = new[] { RoleNames.Staff } }),
            secondApi.PutAsync($"/api/v1/users/{first.Id}/roles", new { roles = new[] { RoleNames.Staff } }));

        // Exactly one demotion wins. The loser is rejected either by the serializable last-admin check
        // (409) or, if the winner committed first, because its own token lost the Admin role (401).
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized));

        var stillAdmin = responses[0].StatusCode == HttpStatusCode.OK ? firstApi : secondApi;
        var remaining = await stillAdmin.GetJsonAsync<PagedResult<UserDetailsResponse>>("/api/v1/users?role=Admin&isActive=true");
        Assert.Equal(1, remaining.TotalCount);
    }
}
