using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Dashboard;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Products;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Tests.SqlServer;

/// <summary>
/// The business workflows through the full HTTP pipeline against <b>real SQL Server</b> (a throwaway
/// <c>AdminFlowDb_Tests_*</c> database built from the real migrations). This covers what SQLite
/// cannot show: <c>decimal(18,2)</c> storage, SQL Server unique-index and foreign-key errors, and
/// SQL Server <c>LIKE</c> semantics. Skipped (not passed) when SQL Server is unavailable.
/// </summary>
public sealed class SqlServerBusinessFlowTests(SqlServerApiFactory factory) : IClassFixture<SqlServerApiFactory>
{
    [SqlServerFact]
    public async Task Order_workflow_prices_reserves_snapshots_and_restores_stock_exactly_once()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var mouse = await admin.CreateProductAsync(price: 19.99m, stock: 10);
        var cable = await admin.CreateProductAsync(price: 0.10m, stock: 100);

        var order = await admin.CreateOrderAsync(customer.Id, (mouse.Id, 3), (cable.Id, 7));

        // 3 x 19.99 + 7 x 0.10 = 60.67; tax 10 % = 6.067 -> 6.07; total 66.74.
        Assert.Equal("Pending", order.Status.ToString());
        Assert.Equal(60.67m, order.Subtotal);
        Assert.Equal(6.07m, order.Tax);
        Assert.Equal(66.74m, order.TotalAmount);
        Assert.Equal(7, await admin.StockOfAsync(mouse.Id));
        Assert.Equal(93, await admin.StockOfAsync(cable.Id));

        // A later price change never reaches the stored order.
        var reprice = await admin.PutAsync($"/api/v1/products/{mouse.Id}", new
        {
            name = mouse.Name,
            sku = mouse.Sku,
            description = mouse.Description,
            price = 25.00m,
            categoryId = mouse.CategoryId
        });
        Assert.Equal(HttpStatusCode.OK, reprice.StatusCode);
        var stored = await admin.GetJsonAsync<OrderDetailsResponse>($"/api/v1/orders/{order.Id}");
        Assert.Equal(19.99m, stored.Items.Single(i => i.ProductId == mouse.Id).UnitPrice);
        Assert.Equal(59.97m, stored.Items.Single(i => i.ProductId == mouse.Id).LineTotal);
        Assert.Equal(66.74m, stored.TotalAmount);

        // Confirm, then cancel: stock comes back once.
        await admin.AdvanceAsync(order.Id, "Confirmed", "Cancelled");
        Assert.Equal(10, await admin.StockOfAsync(mouse.Id));
        Assert.Equal(100, await admin.StockOfAsync(cable.Id));

        var again = await admin.ChangeStatusAsync(order.Id, "Cancelled");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(10, await admin.StockOfAsync(mouse.Id));
        Assert.Equal(100, await admin.StockOfAsync(cable.Id));
    }

    [SqlServerFact]
    public async Task Money_is_stored_as_decimal_18_2_without_precision_loss()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        // Values that binary floating point cannot represent exactly, plus the column maximum.
        foreach (var price in new[] { 0.10m, 0.30m, 1234567.89m, 9999999999999999.99m })
        {
            var product = await admin.CreateProductAsync(price: price, stock: 0);
            var stored = await factory.QueryDbAsync(db =>
                db.Products.AsNoTracking().Where(p => p.Id == product.Id).Select(p => p.Price).SingleAsync());

            Assert.Equal(price, product.Price);
            Assert.Equal(price, stored);
        }
    }

    [SqlServerFact]
    public async Task Order_totals_that_would_overflow_decimal_18_2_are_rejected_cleanly()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(price: 9999999999999999.99m, stock: 10);

        // One unit plus 10 % tax exceeds the largest decimal(18,2) value.
        var response = await admin.PlaceOrderAsync(customer.Id, (product.Id, 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("order.total_out_of_range", await response.GetProblemCodeAsync());
        Assert.Equal(10, await admin.StockOfAsync(product.Id));
    }

    [SqlServerFact]
    public async Task Concurrent_duplicate_skus_produce_one_product_and_clean_409s()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var category = await admin.CreateCategoryAsync();
        var sku = $"RACE-{BusinessApi.Unique()}";

        // The service pre-check cannot see concurrent inserts; the unique index must decide,
        // and its SQL Server error must be mapped to 409 (not 500).
        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => admin.PostAsync("/api/v1/products", new
        {
            name = $"Racer {i}",
            sku = i % 2 == 0 ? sku : sku.ToLowerInvariant(),
            price = 1m,
            categoryId = category.Id,
            initialStock = 1
        })));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        var conflicts = responses.Where(r => r.StatusCode != HttpStatusCode.Created).ToList();
        Assert.All(conflicts, r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        foreach (var conflict in conflicts)
        {
            Assert.Equal("product.duplicate_sku", await conflict.GetProblemCodeAsync());
        }
    }

    [SqlServerFact]
    public async Task Concurrent_duplicate_category_names_produce_one_category_and_clean_409s()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var name = $"Race {BusinessApi.Unique()}";

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => admin.PostAsync("/api/v1/categories", new { name })));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal("category.duplicate_name", await conflict.GetProblemCodeAsync());
        }
    }

    [SqlServerFact]
    public async Task Like_metacharacters_and_injection_payloads_are_searched_literally()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var tag = BusinessApi.Unique();
        var category = await admin.CreateCategoryAsync();
        await admin.CreateProductAsync(name: $"{tag} 100% Cotton [XL]_A", categoryId: category.Id);
        await admin.CreateProductAsync(name: $"{tag} 100 Cotton XL A", categoryId: category.Id);
        await admin.CreateProductAsync(name: $"{tag} O'Brien's \"quoted\"", categoryId: category.Id);

        // Scoped to this test's category, so other tests' data cannot affect the counts.
        async Task<int> CountAsync(string term) =>
            (await admin.GetJsonAsync<PagedResult<ProductResponse>>(
                $"/api/v1/products?pageSize=100&categoryId={category.Id}&search={Uri.EscapeDataString(term)}")).TotalCount;

        Assert.Equal(1, await CountAsync("100%"));      // % is not a wildcard
        Assert.Equal(1, await CountAsync("[XL]"));      // [..] is not a SQL Server character class
        Assert.Equal(1, await CountAsync("O'Brien"));   // quotes are data, not SQL
        Assert.Equal(0, await CountAsync("' OR '1'='1"));
        Assert.Equal(0, await CountAsync("'; DROP TABLE Products;--"));

        // Every product is still there.
        var all = await admin.GetJsonAsync<PagedResult<ProductResponse>>($"/api/v1/products?pageSize=100&search={tag}");
        Assert.Equal(3, all.TotalCount);
    }

    [SqlServerFact]
    public async Task Foreign_keys_protect_order_history_and_allow_deleting_customers_without_orders()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var withOrders = await admin.CreateCustomerAsync();
        var withoutOrders = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(stock: 5);
        await admin.CreateOrderAsync(withOrders.Id, (product.Id, 1));

        var blocked = await admin.DeleteAsync($"/api/v1/customers/{withOrders.Id}");
        var allowed = await admin.DeleteAsync($"/api/v1/customers/{withoutOrders.Id}");

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("customer.has_orders", await blocked.GetProblemCodeAsync());
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/customers/{withoutOrders.Id}")).StatusCode);
    }

    [SqlServerFact]
    public async Task Dashboard_revenue_counts_confirmed_orders_and_excludes_pending_and_cancelled()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var before = await admin.GetJsonAsync<DashboardSummaryResponse>("/api/v1/dashboard/summary");
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(price: 10.00m, stock: 50);

        var confirmed = await admin.CreateOrderAsync(customer.Id, (product.Id, 2)); // 22.00 incl. tax
        await admin.AdvanceAsync(confirmed.Id, "Confirmed");
        await admin.CreateOrderAsync(customer.Id, (product.Id, 5));                  // pending: not revenue
        var cancelled = await admin.CreateOrderAsync(customer.Id, (product.Id, 3));
        await admin.AdvanceAsync(cancelled.Id, "Cancelled");

        var after = await admin.GetJsonAsync<DashboardSummaryResponse>("/api/v1/dashboard/summary");

        Assert.Equal(22.00m, after.TotalRevenue - before.TotalRevenue);
        Assert.Equal(3, after.TotalOrders - before.TotalOrders);
        Assert.Equal(1, after.PendingOrders - before.PendingOrders);
        Assert.Equal(1, after.CancelledOrders - before.CancelledOrders);
    }

    [SqlServerFact]
    public async Task Search_sort_and_paging_work_together_on_sql_server()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var tag = BusinessApi.Unique();
        for (var i = 1; i <= 25; i++)
        {
            await admin.CreateCustomerAsync(lastName: $"{tag}{i:D2}");
        }

        var page3 = await admin.GetJsonAsync<PagedResult<CustomerResponse>>(
            $"/api/v1/customers?search={tag}&sortBy=lastName&sortDirection=desc&page=3&pageSize=10");

        Assert.Equal(25, page3.TotalCount);
        Assert.Equal(3, page3.TotalPages);
        Assert.False(page3.HasNextPage);
        Assert.Equal([$"{tag}05", $"{tag}04", $"{tag}03", $"{tag}02", $"{tag}01"], page3.Items.Select(c => c.LastName));
    }

    [SqlServerFact]
    public async Task Unicode_and_markup_are_stored_and_returned_verbatim_as_json_data()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        const string payload = "Café <script>alert('x')</script> 日本 é";

        var created = await admin.PostAsync("/api/v1/categories", new { name = $"{payload} {BusinessApi.Unique()}", description = payload });
        var category = await created.Content.ReadFromJsonAsync<Application.Features.Categories.CategoryResponse>(BusinessApi.Json);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("application/json", created.Content.Headers.ContentType?.MediaType);
        Assert.Equal(payload, category!.Description);
        Assert.StartsWith(payload, category.Name, StringComparison.Ordinal);
    }
}
