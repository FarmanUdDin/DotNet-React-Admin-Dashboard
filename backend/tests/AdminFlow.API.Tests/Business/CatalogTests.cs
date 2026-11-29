using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Application.Features.Products;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Business;

public sealed class CategoryTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Manager_can_create_get_update_and_deactivate_a_category()
    {
        var api = await BusinessApi.SignInAsync(factory, RoleNames.Manager);

        var created = await api.CreateCategoryAsync($"Office {BusinessApi.Unique()}");
        Assert.True(created.IsActive);
        Assert.Equal(0, created.ProductCount);

        var fetched = await api.GetJsonAsync<CategoryResponse>($"/api/v1/categories/{created.Id}");
        Assert.Equal(created.Name, fetched.Name);

        var update = await api.PutAsync($"/api/v1/categories/{created.Id}", new { name = created.Name + " Supplies", description = "Desks" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<CategoryResponse>(BusinessApi.Json);
        Assert.Equal(created.Name + " Supplies", updated!.Name);
        Assert.Equal("Desks", updated.Description);

        var deactivate = await api.PatchAsync($"/api/v1/categories/{created.Id}/status", new { isActive = false });
        var deactivated = await deactivate.Content.ReadFromJsonAsync<CategoryResponse>(BusinessApi.Json);
        Assert.False(deactivated!.IsActive);
    }

    [Fact]
    public async Task Created_category_returns_201_with_location()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        var response = await api.PostAsync("/api/v1/categories", new { name = $"Loc {BusinessApi.Unique()}" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("/api/v1/categories/", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Duplicate_category_name_returns_409()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var name = $"Dup {BusinessApi.Unique()}";
        await api.CreateCategoryAsync(name);

        var duplicate = await api.PostAsync("/api/v1/categories", new { name });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("category.duplicate_name", await duplicate.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Renaming_to_an_existing_name_returns_409()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var first = await api.CreateCategoryAsync();
        var second = await api.CreateCategoryAsync();

        var response = await api.PutAsync($"/api/v1/categories/{second.Id}", new { name = first.Name });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Category_name_is_required(string? name)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await api.PostAsync("/api/v1/categories", new { name })).StatusCode);
    }

    [Fact]
    public async Task Filtering_by_status_and_unknown_ids()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var inactive = await api.CreateCategoryAsync($"Inactive {BusinessApi.Unique()}");
        await api.PatchAsync($"/api/v1/categories/{inactive.Id}/status", new { isActive = false });

        var page = await api.GetJsonAsync<PagedResult<CategoryResponse>>("/api/v1/categories?isActive=false&pageSize=100");
        Assert.Contains(page.Items, c => c.Id == inactive.Id);
        Assert.All(page.Items, c => Assert.False(c.IsActive));

        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"/api/v1/categories/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_read_but_not_write_categories()
    {
        var staff = await BusinessApi.SignInAsync(factory, RoleNames.Staff);

        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/v1/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync("/api/v1/categories", new { name = "Nope" })).StatusCode);
    }
}

public sealed class ProductTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Product_is_created_with_normalised_sku_and_category()
    {
        var api = await BusinessApi.SignInAsync(factory, RoleNames.Manager);
        var category = await api.CreateCategoryAsync();
        var sku = $"kb-{BusinessApi.Unique()}".ToLowerInvariant();

        var product = await api.CreateProductAsync(price: 49.99m, stock: 12, categoryId: category.Id, sku: sku);

        Assert.Equal(sku.ToUpperInvariant(), product.Sku);
        Assert.Equal(49.99m, product.Price);
        Assert.Equal(12, product.StockQuantity);
        Assert.Equal(category.Name, product.CategoryName);
        Assert.True(product.IsActive);
    }

    [Fact]
    public async Task Duplicate_sku_is_rejected_case_insensitively()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var sku = $"DUP-{BusinessApi.Unique()}";
        await api.CreateProductAsync(sku: sku);

        var category = await api.CreateCategoryAsync();
        var response = await api.PostAsync("/api/v1/products", new
        {
            name = "Other", sku = sku.ToLowerInvariant(), price = 1m, categoryId = category.Id
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("product.duplicate_sku", await response.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Unknown_or_inactive_category_is_rejected()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var inactive = await api.CreateCategoryAsync();
        await api.PatchAsync($"/api/v1/categories/{inactive.Id}/status", new { isActive = false });

        foreach (var categoryId in new[] { Guid.NewGuid(), inactive.Id })
        {
            var response = await api.PostAsync("/api/v1/products", new
            {
                name = "Orphan", sku = $"ORPH-{BusinessApi.Unique()}", price = 1m, categoryId
            });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("CategoryId", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1, 0)]       // negative price
    [InlineData(1.005, 0)]    // more than two decimals
    [InlineData(10, -1)]      // negative opening stock
    public async Task Invalid_price_or_stock_is_rejected(decimal price, int stock)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var category = await api.CreateCategoryAsync();

        var response = await api.PostAsync("/api/v1/products", new
        {
            name = "Bad", sku = $"BAD-{BusinessApi.Unique()}", price, categoryId = category.Id, initialStock = stock
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Stock_adjustments_are_relative_and_cannot_go_negative()
    {
        var api = await BusinessApi.SignInAsync(factory, RoleNames.Manager);
        var product = await api.CreateProductAsync(stock: 5);

        var receive = await api.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = 10 });
        var received = await receive.Content.ReadFromJsonAsync<StockAdjustmentResponse>(BusinessApi.Json);
        Assert.Equal(15, received!.StockQuantity);

        var remove = await api.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = -15 });
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal(0, await api.StockOfAsync(product.Id));

        var negative = await api.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = -1 });
        Assert.Equal(HttpStatusCode.Conflict, negative.StatusCode);
        Assert.Equal("product.insufficient_stock", await negative.GetProblemCodeAsync());
        Assert.Equal(0, await api.StockOfAsync(product.Id));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await api.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await api.PatchAsync($"/api/v1/products/{Guid.NewGuid()}/stock", new { quantityChange = 1 })).StatusCode);
    }

    [Fact]
    public async Task Update_changes_details_and_price_but_never_stock()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var product = await api.CreateProductAsync(price: 10m, stock: 7);

        var response = await api.PutAsync($"/api/v1/products/{product.Id}", new
        {
            name = "Renamed", sku = product.Sku, price = 12.50m, categoryId = product.CategoryId,
            stockQuantity = 9999, initialStock = 9999
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ProductResponse>(BusinessApi.Json);
        Assert.Equal("Renamed", updated!.Name);
        Assert.Equal(12.50m, updated.Price);
        Assert.Equal(7, updated.StockQuantity);
    }

    [Fact]
    public async Task Search_filter_sort_and_pagination_run_together()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var category = await api.CreateCategoryAsync();
        var tag = BusinessApi.Unique();
        for (var i = 1; i <= 12; i++)
        {
            await api.CreateProductAsync(price: i, categoryId: category.Id, name: $"Widget {tag} {i:00}");
        }

        var page2 = await api.GetJsonAsync<PagedResult<ProductResponse>>(
            $"/api/v1/products?search={tag}&categoryId={category.Id}&sortBy=price&sortDirection=desc&page=2&pageSize=5");

        Assert.Equal(12, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.True(page2.HasPreviousPage);
        Assert.True(page2.HasNextPage);
        Assert.Equal([7m, 6m, 5m, 4m, 3m], page2.Items.Select(p => p.Price));

        var bySku = await api.GetJsonAsync<PagedResult<ProductResponse>>(
            $"/api/v1/products?search={page2.Items[0].Sku.ToLowerInvariant()}");
        Assert.Single(bySku.Items);
    }

    [Fact]
    public async Task Search_wildcards_are_treated_literally()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        await api.CreateProductAsync(name: $"Plain {BusinessApi.Unique()}");

        var page = await api.GetJsonAsync<PagedResult<ProductResponse>>("/api/v1/products?search=%25&pageSize=100");

        Assert.Empty(page.Items);
    }

    [Theory]
    [InlineData("sortBy=password")]
    [InlineData("sortBy=name;DROP TABLE Products")]
    [InlineData("sortDirection=sideways")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=0")]
    [InlineData("page=0")]
    public async Task Invalid_list_parameters_return_400(string query)
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync($"/api/v1/products?{query}")).StatusCode);
    }

    [Fact]
    public async Task Defaults_are_page_1_size_10()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);

        var page = await api.GetJsonAsync<PagedResult<ProductResponse>>("/api/v1/products");

        Assert.Equal(1, page.Page);
        Assert.Equal(10, page.PageSize);
    }

    [Fact]
    public async Task Products_are_deactivated_not_deleted()
    {
        var api = await BusinessApi.SignInAdminAsync(factory);
        var product = await api.CreateProductAsync();

        var response = await api.PatchAsync($"/api/v1/products/{product.Id}/status", new { isActive = false });

        Assert.False((await response.Content.ReadFromJsonAsync<ProductResponse>(BusinessApi.Json))!.IsActive);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await api.DeleteAsync($"/api/v1/products/{product.Id}")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_read_but_not_manage_products_or_stock()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var product = await admin.CreateProductAsync();
        var staff = await BusinessApi.SignInAsync(factory, RoleNames.Staff);

        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/v1/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PatchAsync($"/api/v1/products/{product.Id}/stock", new { quantityChange = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsync($"/api/v1/products/{product.Id}", new { })).StatusCode);
    }
}
