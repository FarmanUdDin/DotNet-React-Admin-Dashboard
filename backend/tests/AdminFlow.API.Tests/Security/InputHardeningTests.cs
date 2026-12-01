using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Products;

namespace AdminFlow.API.Tests.Security;

/// <summary>
/// Hostile and malformed input sent straight to the API: it is rejected with 400/404/415 or treated
/// as plain data, never executed and never a 500.
/// </summary>
public sealed class InputHardeningTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    public static readonly string[] ListEndpoints =
    [
        "/api/v1/products", "/api/v1/categories", "/api/v1/customers", "/api/v1/orders", "/api/v1/users"
    ];

    public static TheoryData<string, string> InjectionSearches()
    {
        string[] payloads =
        [
            "' OR '1'='1",
            "'; DROP TABLE Products;--",
            "1; WAITFOR DELAY '0:0:5'--",
            "%' UNION SELECT PasswordHash FROM AspNetUsers--",
            "<script>alert(1)</script>",
            "[a-z]%_\\",
        ];

        var data = new TheoryData<string, string>();
        foreach (var endpoint in ListEndpoints)
        {
            foreach (var payload in payloads)
            {
                data.Add(endpoint, payload);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InjectionSearches))]
    public async Task Injection_payloads_in_search_are_treated_as_literal_text(string endpoint, string payload)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var product = await admin.CreateProductAsync();

        var response = await admin.GetAsync($"{endpoint}?search={Uri.EscapeDataString(payload)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The data is untouched and still readable.
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/products/{product.Id}")).StatusCode);
    }

    public static TheoryData<string, string> InvalidListParameters()
    {
        string[] queries = ["page=0", "page=-1", "pageSize=0", "pageSize=101", "pageSize=abc", "sortBy=PasswordHash", "sortDirection=sideways"];
        var data = new TheoryData<string, string>();
        foreach (var endpoint in ListEndpoints)
        {
            foreach (var query in queries)
            {
                data.Add(endpoint, query);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidListParameters))]
    public async Task Invalid_paging_and_sorting_return_400_on_every_list(string endpoint, string query)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var response = await admin.GetAsync($"{endpoint}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Search_longer_than_the_limit_is_rejected()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var response = await admin.GetAsync($"/api/v1/products?search={new string('a', 101)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/products/not-a-guid")]
    [InlineData("/api/v1/customers/123")]
    [InlineData("/api/v1/orders/00000000-0000-0000-0000-00000000000Z")]
    [InlineData("/api/v1/users/%27%20OR%201%3D1")]
    public async Task Invalid_guids_in_routes_do_not_match_any_endpoint(string url)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("{\"name\":\"X\",\"sku\":\"X-1\",\"price\":1,\"categoryId\":\"not-a-guid\"}")]
    [InlineData("{\"name\":\"X\",\"sku\":\"X-1\",\"price\":\"cheap\",\"categoryId\":\"6f9619ff-8b86-d011-b42d-00cf4fc964ff\"}")]
    [InlineData("{\"name\":\"X\",\"sku\":\"X-1\",\"price\":1e400,\"categoryId\":\"6f9619ff-8b86-d011-b42d-00cf4fc964ff\"}")]
    [InlineData("{\"name\":[\"array\"],\"sku\":\"X-1\",\"price\":1,\"categoryId\":\"6f9619ff-8b86-d011-b42d-00cf4fc964ff\"}")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task Malformed_or_mistyped_json_returns_400(string body)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var response = await admin.Client.PostAsync("/api/v1/products", new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Non_json_content_types_are_rejected_with_415()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var content = new StringContent("name=Office", Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");

        var response = await admin.Client.PostAsync("/api/v1/categories", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Theory]
    [InlineData("1")]          // integers are not accepted for enums
    [InlineData("\"Teleported\"")]
    [InlineData("null")]
    public async Task Invalid_order_status_values_return_400(string statusJson)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var customer = await admin.CreateCustomerAsync();
        var product = await admin.CreateProductAsync();
        var order = await admin.CreateOrderAsync(customer.Id, (product.Id, 1));

        var response = await admin.Client.PatchAsync($"/api/v1/orders/{order.Id}/status",
            new StringContent($"{{\"status\":{statusJson}}}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Oversized_text_fields_are_rejected()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var category = await admin.CreateCategoryAsync();

        var response = await admin.PostAsync("/api/v1/products", new
        {
            name = new string('N', 10_000),
            sku = "BIG-1",
            price = 1m,
            categoryId = category.Id,
            description = new string('D', 100_000)
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_fields_cannot_set_server_controlled_values()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var category = await admin.CreateCategoryAsync();
        var forgedId = Guid.NewGuid();

        var response = await admin.PostAsync("/api/v1/products", new
        {
            id = forgedId,
            name = "Overposting probe",
            sku = $"OVR-{BusinessApi.Unique()}",
            price = 5m,
            categoryId = category.Id,
            initialStock = 3,
            stockQuantity = 999_999,
            isActive = false,
            createdAt = "2000-01-01T00:00:00Z"
        });

        var product = await BusinessApi.ReadCreatedAsync<ProductResponse>(response);
        Assert.NotEqual(forgedId, product.Id);
        Assert.Equal(3, product.StockQuantity);
        Assert.True(product.IsActive);
        Assert.True(product.CreatedAt.Year >= 2025);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, -5)]
    public async Task Negative_prices_and_stock_are_rejected(decimal price, int stock)
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var category = await admin.CreateCategoryAsync();

        var response = await admin.PostAsync("/api/v1/products", new
        {
            name = "Negative",
            sku = $"NEG-{BusinessApi.Unique()}",
            price,
            categoryId = category.Id,
            initialStock = stock
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var list = await admin.GetJsonAsync<PagedResult<ProductResponse>>("/api/v1/products?search=Negative");
        Assert.Equal(0, list.TotalCount);
    }
}
