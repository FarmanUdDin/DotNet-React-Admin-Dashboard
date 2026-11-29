using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Business;

/// <summary>Order workflow over SQLite. Concurrency is verified against SQL Server in <c>SqlServerConcurrencyTests</c>.</summary>
public sealed class OrderTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Order_with_several_items_is_priced_by_the_server()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var mouse = await api.CreateProductAsync(price: 19.99m, stock: 10);
        var keyboard = await api.CreateProductAsync(price: 45.50m, stock: 10);

        var order = await api.CreateOrderAsync(customer.Id, (mouse.Id, 3), (keyboard.Id, 2));

        // 3 × 19.99 = 59.97; 2 × 45.50 = 91.00; subtotal 150.97; tax 10 % = 15.097 → 15.10; total 166.07
        Assert.Equal(2, order.Items.Count);
        Assert.Equal(59.97m, order.Items.Single(i => i.ProductId == mouse.Id).LineTotal);
        Assert.Equal(91.00m, order.Items.Single(i => i.ProductId == keyboard.Id).LineTotal);
        Assert.Equal(150.97m, order.Subtotal);
        Assert.Equal(15.10m, order.Tax);
        Assert.Equal(166.07m, order.TotalAmount);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal([OrderStatus.Confirmed, OrderStatus.Cancelled], order.AllowedTransitions);
        Assert.Matches("^ORD-[0-9]{8}-[0-9A-HJKMNP-TV-Z]{8}$", order.OrderNumber);
        Assert.Equal(customer.Id, order.Customer.Id);
    }

    [Fact]
    public async Task Stock_is_reserved_when_the_order_is_created()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(stock: 10);

        await api.CreateOrderAsync(customer.Id, (product.Id, 4));

        Assert.Equal(6, await api.StockOfAsync(product.Id));
    }

    [Fact]
    public async Task Client_supplied_prices_and_totals_are_ignored()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(price: 100m, stock: 5);

        var response = await api.PostAsync("/api/v1/orders", new
        {
            customerId = customer.Id,
            subtotal = 0.01m,
            tax = 0m,
            totalAmount = 0.01m,
            items = new[] { new { productId = product.Id, quantity = 1, unitPrice = 0.01m, lineTotal = 0.01m } }
        });

        var order = await BusinessApi.ReadCreatedAsync<OrderDetailsResponse>(response);
        Assert.Equal(100m, order.Items.Single().UnitPrice);
        Assert.Equal(110m, order.TotalAmount);
    }

    [Fact]
    public async Task Duplicate_lines_for_one_product_are_merged()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(price: 5m, stock: 10);

        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 2), (product.Id, 3));

        var line = Assert.Single(order.Items);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(5, await api.StockOfAsync(product.Id));
    }

    [Fact]
    public async Task Historical_unit_price_is_preserved_after_a_price_change()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(price: 25m, stock: 10);
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 2));

        await api.PutAsync($"/api/v1/products/{product.Id}", new
        {
            name = product.Name, sku = product.Sku, price = 99m, categoryId = product.CategoryId
        });

        var reloaded = await api.GetJsonAsync<OrderDetailsResponse>($"/api/v1/orders/{order.Id}");
        Assert.Equal(25m, reloaded.Items.Single().UnitPrice);
        Assert.Equal(55m, reloaded.TotalAmount);

        var items = await api.GetJsonAsync<List<OrderItemResponse>>($"/api/v1/orders/{order.Id}/items");
        Assert.Equal(25m, items.Single().UnitPrice);
    }

    [Fact]
    public async Task Insufficient_stock_rejects_the_whole_order_and_rolls_back_other_lines()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var plenty = await api.CreateProductAsync(stock: 50);
        var scarce = await api.CreateProductAsync(stock: 2);
        var before = (await api.GetJsonAsync<PagedResult<OrderSummaryResponse>>($"/api/v1/customers/{customer.Id}/orders")).TotalCount;

        var response = await api.PlaceOrderAsync(customer.Id, (plenty.Id, 10), (scarce.Id, 3));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("order.insufficient_stock", await response.GetProblemCodeAsync());
        Assert.Contains(scarce.Sku, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Atomic: the line that could be reserved was rolled back, and no order exists.
        Assert.Equal(50, await api.StockOfAsync(plenty.Id));
        Assert.Equal(2, await api.StockOfAsync(scarce.Id));
        var after = (await api.GetJsonAsync<PagedResult<OrderSummaryResponse>>($"/api/v1/customers/{customer.Id}/orders")).TotalCount;
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task Unknown_customer_and_unknown_or_inactive_products_return_400()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        var inactive = await api.CreateProductAsync(stock: 5);
        await api.PatchAsync($"/api/v1/products/{inactive.Id}/status", new { isActive = false });

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(Guid.NewGuid(), (product.Id, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(customer.Id, (Guid.NewGuid(), 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(customer.Id, (inactive.Id, 1))).StatusCode);
        Assert.Equal(5, await api.StockOfAsync(inactive.Id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(10_001)]
    public async Task Invalid_quantities_return_400(int quantity)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(customer.Id, (product.Id, quantity))).StatusCode);
    }

    [Fact]
    public async Task Order_without_items_returns_400()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(customer.Id)).StatusCode);
    }

    [Fact]
    public async Task Valid_transitions_run_through_to_delivered()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 1));

        var delivered = await api.AdvanceAsync(order.Id, "Confirmed", "Processing", "Shipped", "Delivered");

        Assert.Equal(OrderStatus.Delivered, delivered.Status);
        Assert.Empty(delivered.AllowedTransitions);
    }

    [Theory]
    [InlineData("Shipped")]
    [InlineData("Delivered")]
    [InlineData("Pending")]
    public async Task Invalid_transitions_return_409(string target)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 1));

        var response = await api.ChangeStatusAsync(order.Id, target);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("order.invalid_status_transition", await response.GetProblemCodeAsync());
    }

    [Theory]
    [InlineData("Bogus")]
    [InlineData("3")]
    public async Task Unknown_status_values_return_400(string status)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 1));

        Assert.Equal(HttpStatusCode.BadRequest, (await api.ChangeStatusAsync(order.Id, status)).StatusCode);
    }

    [Fact]
    public async Task Cancellation_restores_stock_exactly_once()
    {
        var api = await BusinessApi.SignInAsync(factory, RoleNames.Manager);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(stock: 10);
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 4));
        await api.AdvanceAsync(order.Id, "Confirmed", "Processing");
        Assert.Equal(6, await api.StockOfAsync(product.Id));

        var cancelled = await api.ChangeStatusAsync(order.Id, "Cancelled");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal(10, await api.StockOfAsync(product.Id));

        var again = await api.ChangeStatusAsync(order.Id, "Cancelled");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(10, await api.StockOfAsync(product.Id));
    }

    [Fact]
    public async Task Cancellation_after_shipment_is_rejected_and_stock_is_unchanged()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(stock: 10);
        var order = await api.CreateOrderAsync(customer.Id, (product.Id, 3));
        await api.AdvanceAsync(order.Id, "Confirmed", "Processing", "Shipped");

        var response = await api.ChangeStatusAsync(order.Id, "Cancelled");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(7, await api.StockOfAsync(product.Id));
    }

    [Fact]
    public async Task Staff_can_create_and_progress_orders_but_not_cancel_them()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync(stock: 10);
        var staff = await BusinessApi.SignInAsync(factory, RoleNames.Staff);

        var order = await staff.CreateOrderAsync(customer.Id, (product.Id, 1));
        Assert.Equal(HttpStatusCode.OK, (await staff.ChangeStatusAsync(order.Id, "Confirmed")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.ChangeStatusAsync(order.Id, "Cancelled")).StatusCode);
        Assert.Equal(9, await admin.StockOfAsync(product.Id));
    }

    [Fact]
    public async Task Orders_can_be_filtered_by_status_and_searched_by_number()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        var confirmed = await api.CreateOrderAsync(customer.Id, (product.Id, 1));
        await api.AdvanceAsync(confirmed.Id, "Confirmed");
        await api.CreateOrderAsync(customer.Id, (product.Id, 1));

        var byStatus = await api.GetJsonAsync<PagedResult<OrderSummaryResponse>>(
            $"/api/v1/orders?status=Confirmed&customerId={customer.Id}");
        Assert.Equal(confirmed.Id, Assert.Single(byStatus.Items).Id);

        var byNumber = await api.GetJsonAsync<PagedResult<OrderSummaryResponse>>(
            $"/api/v1/orders?search={confirmed.OrderNumber[^8..].ToLowerInvariant()}");
        Assert.Equal(confirmed.Id, Assert.Single(byNumber.Items).Id);
    }

    [Fact]
    public async Task Invalid_date_range_returns_400_and_missing_order_404()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/v1/orders?from=2026-02-01&to=2026-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"/api/v1/orders/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"/api/v1/orders/{Guid.NewGuid()}/items")).StatusCode);
    }
}
