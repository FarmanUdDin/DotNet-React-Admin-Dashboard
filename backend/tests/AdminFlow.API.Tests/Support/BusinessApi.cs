using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Products;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Support;

/// <summary>An authenticated client for the business endpoints, plus helpers that create fictional test data.</summary>
public sealed class BusinessApi(HttpClient client)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public HttpClient Client { get; } = client;

    /// <summary>Signs in a new user with the role and returns a client that sends their bearer token.</summary>
    public static async Task<BusinessApi> SignInAsync(AdminFlowApiFactory factory, string role)
    {
        var user = await factory.CreateUserAsync(role);
        return await SignInAsync(factory, user);
    }

    public static async Task<BusinessApi> SignInAsync(AdminFlowApiFactory factory, TestUser user)
    {
        var client = factory.CreateApiClient();
        var session = await client.LoginSuccessfullyAsync(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return new BusinessApi(client);
    }

    public static Task<BusinessApi> SignInAdminAsync(AdminFlowApiFactory factory) =>
        SignInAsync(factory, new TestUser(Guid.Empty, AdminFlowApiFactory.AdminEmail, AdminFlowApiFactory.DefaultPassword));

    public Task<HttpResponseMessage> GetAsync(string url) => Client.GetAsync(url);

    public Task<HttpResponseMessage> PostAsync(string url, object body) => Client.PostAsJsonAsync(url, body, Json);

    public Task<HttpResponseMessage> PutAsync(string url, object body) => Client.PutAsJsonAsync(url, body, Json);

    public Task<HttpResponseMessage> PatchAsync(string url, object body) =>
        Client.PatchAsync(url, JsonContent.Create(body, options: Json));

    public Task<HttpResponseMessage> DeleteAsync(string url) => Client.DeleteAsync(url);

    public async Task<T> GetJsonAsync<T>(string url)
    {
        var response = await Client.GetAsync(url);
        await EnsureAsync(response, HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public async Task<CategoryResponse> CreateCategoryAsync(string? name = null) =>
        await ReadCreatedAsync<CategoryResponse>(await PostAsync("/api/v1/categories",
            new { name = name ?? $"Category {Unique()}", description = "Fictional test category" }));

    public async Task<ProductResponse> CreateProductAsync(
        decimal price = 10m,
        int stock = 100,
        Guid? categoryId = null,
        string? name = null,
        string? sku = null)
    {
        categoryId ??= (await CreateCategoryAsync()).Id;
        return await ReadCreatedAsync<ProductResponse>(await PostAsync("/api/v1/products", new
        {
            name = name ?? $"Product {Unique()}",
            sku = sku ?? $"SKU-{Unique()}",
            description = "Fictional test product",
            price,
            categoryId,
            initialStock = stock
        }));
    }

    public async Task<CustomerResponse> CreateCustomerAsync(string? lastName = null, string? phone = null) =>
        await ReadCreatedAsync<CustomerResponse>(await PostAsync("/api/v1/customers", new
        {
            firstName = "Test",
            lastName = lastName ?? $"Customer{Unique()}",
            email = $"customer-{Unique()}@example.test",
            phoneNumber = phone ?? "+1 555 0100",
            city = "Springfield",
            country = "Testland"
        }));

    public Task<HttpResponseMessage> PlaceOrderAsync(Guid customerId, params (Guid ProductId, int Quantity)[] items) =>
        PostAsync("/api/v1/orders", new
        {
            customerId,
            notes = "Fictional test order",
            items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity })
        });

    public async Task<OrderDetailsResponse> CreateOrderAsync(Guid customerId, params (Guid ProductId, int Quantity)[] items) =>
        await ReadCreatedAsync<OrderDetailsResponse>(await PlaceOrderAsync(customerId, items));

    public Task<HttpResponseMessage> ChangeStatusAsync(Guid orderId, string status) =>
        PatchAsync($"/api/v1/orders/{orderId}/status", new { status });

    public async Task<OrderDetailsResponse> AdvanceAsync(Guid orderId, params string[] statuses)
    {
        OrderDetailsResponse? order = null;
        foreach (var status in statuses)
        {
            var response = await ChangeStatusAsync(orderId, status);
            await EnsureAsync(response, HttpStatusCode.OK);
            order = await response.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json);
        }

        return order!;
    }

    public async Task<int> StockOfAsync(Guid productId) =>
        (await GetJsonAsync<ProductResponse>($"/api/v1/products/{productId}")).StockQuantity;

    public static async Task<T> ReadCreatedAsync<T>(HttpResponseMessage response)
    {
        await EnsureAsync(response, HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task EnsureAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            throw new Xunit.Sdk.XunitException(
                $"Expected {(int)expected} but got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    public static string Unique() => Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();

    public static string[] AllRoles => [RoleNames.Admin, RoleNames.Manager, RoleNames.Staff];
}
