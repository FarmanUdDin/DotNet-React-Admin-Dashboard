using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Business;

public sealed class CustomerTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Customer_is_created_and_updated()
    {
        var api = await BusinessApi.SignInAsync(factory, RoleNames.Manager);
        var customer = await api.CreateCustomerAsync();

        Assert.True(customer.IsActive);
        Assert.Equal(0, customer.OrderCount);

        var response = await api.PutAsync($"/api/v1/customers/{customer.Id}", new
        {
            firstName = "Grace", lastName = "Hopper", email = "grace@example.test", phoneNumber = "+1 555 0199", city = "Arlington"
        });

        var updated = await response.Content.ReadFromJsonAsync<CustomerResponse>(BusinessApi.Json);
        Assert.Equal("Hopper", updated!.LastName);
        Assert.Equal("Arlington", updated.City);
        Assert.Null(updated.Country);
    }

    [Theory]
    [InlineData("not-an-email", "Doe")]
    [InlineData("a@example.test", "")]
    public async Task Invalid_email_or_missing_name_returns_400(string email, string lastName)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        var response = await api.PostAsync("/api/v1/customers", new { firstName = "Jo", lastName, email });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Email_is_not_unique_for_customers()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var body = new { firstName = "Shared", lastName = "Mailbox", email = "office@example.test" };

        Assert.Equal(HttpStatusCode.Created, (await api.PostAsync("/api/v1/customers", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await api.PostAsync("/api/v1/customers", body)).StatusCode);
    }

    [Fact]
    public async Task Search_matches_last_name_email_and_phone()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var lastName = $"Zed{BusinessApi.Unique()}";
        var phone = $"+44 20 {Random.Shared.Next(1000, 9999)} {Random.Shared.Next(1000, 9999)}";
        var customer = await api.CreateCustomerAsync(lastName, phone);

        foreach (var term in new[] { lastName.ToLowerInvariant(), customer.Email, phone[^4..] })
        {
            var page = await api.GetJsonAsync<PagedResult<CustomerResponse>>($"/api/v1/customers?search={Uri.EscapeDataString(term)}");
            Assert.Contains(page.Items, c => c.Id == customer.Id);
        }
    }

    [Fact]
    public async Task Customer_without_orders_can_be_deleted_but_one_with_orders_cannot()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var unused = await api.CreateCustomerAsync();
        var buyer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync(stock: 10);
        await api.CreateOrderAsync(buyer.Id, (product.Id, 1));

        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync($"/api/v1/customers/{unused.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"/api/v1/customers/{unused.Id}")).StatusCode);

        var blocked = await api.DeleteAsync($"/api/v1/customers/{buyer.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("customer.has_orders", await blocked.GetProblemCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync($"/api/v1/customers/{buyer.Id}")).StatusCode);
    }

    [Fact]
    public async Task Customer_orders_endpoint_lists_only_that_customers_orders()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var product = await api.CreateProductAsync(stock: 10);
        var alice = await api.CreateCustomerAsync();
        var bob = await api.CreateCustomerAsync();
        await api.CreateOrderAsync(alice.Id, (product.Id, 1));
        await api.CreateOrderAsync(alice.Id, (product.Id, 1));
        await api.CreateOrderAsync(bob.Id, (product.Id, 1));

        var page = await api.GetJsonAsync<PagedResult<OrderSummaryResponse>>($"/api/v1/customers/{alice.Id}/orders");

        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Items, o => Assert.Equal(alice.Id, o.CustomerId));
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"/api/v1/customers/{Guid.NewGuid()}/orders")).StatusCode);
    }

    [Fact]
    public async Task Deactivated_customers_are_filtered_and_cannot_order()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var customer = await api.CreateCustomerAsync();
        var product = await api.CreateProductAsync();
        await api.PatchAsync($"/api/v1/customers/{customer.Id}/status", new { isActive = false });

        var inactive = await api.GetJsonAsync<PagedResult<CustomerResponse>>("/api/v1/customers?isActive=false&pageSize=100");
        Assert.Contains(inactive.Items, c => c.Id == customer.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PlaceOrderAsync(customer.Id, (product.Id, 1))).StatusCode);
    }

    [Fact]
    public async Task Staff_can_view_but_not_manage_customers()
    {
        var staff = await BusinessApi.SignInAsync(factory, RoleNames.Staff);

        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await staff.PostAsync("/api/v1/customers", new { firstName = "A", lastName = "B", email = "a@example.test" })).StatusCode);
    }
}
