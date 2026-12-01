using AdminFlow.Application.Common;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Dashboard;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Products;
using AdminFlow.Application.Features.Users;
using AdminFlow.Application.Tests.Support;
using AdminFlow.Domain.Enums;

namespace AdminFlow.Application.Tests.Features;

/// <summary>
/// The request DTOs carry the API's input rules as DataAnnotations; ASP.NET Core turns any
/// failure into a 400 ValidationProblemDetails before a service runs.
/// </summary>
public sealed class ProductRequestValidationTests
{
    private static CreateProductRequest Valid() => new()
    {
        Name = "Wireless Mouse",
        Sku = "WM-100",
        Price = 24.99m,
        CategoryId = Guid.NewGuid(),
        InitialStock = 10
    };

    [Fact]
    public void A_complete_request_is_valid() => Validation.AssertValid(Valid());

    [Theory]
    [InlineData("WM-100")]
    [InlineData("wm.100_a")]
    [InlineData("  padded-1  ")]
    public void Sku_accepts_letters_digits_dot_underscore_and_dash(string sku) =>
        Validation.AssertValid(Valid() with { Sku = sku });

    [Theory]
    [InlineData("")]
    [InlineData("bad sku")]
    [InlineData("-leading-dash")]
    [InlineData("<script>")]
    [InlineData("SKU'; DROP TABLE Products;--")]
    public void Sku_rejects_other_characters(string sku) =>
        Validation.AssertInvalid(Valid() with { Sku = sku }, nameof(CreateProductRequest.Sku));

    [Fact]
    public void Sku_is_limited_to_64_characters() =>
        Validation.AssertInvalid(Valid() with { Sku = new string('A', 65) }, nameof(CreateProductRequest.Sku));

    [Fact]
    public void Name_is_required_and_limited_to_200_characters()
    {
        Validation.AssertInvalid(Valid() with { Name = "" }, nameof(CreateProductRequest.Name));
        Validation.AssertInvalid(Valid() with { Name = new string('n', 201) }, nameof(CreateProductRequest.Name));
    }

    [Fact]
    public void Description_is_limited_to_2000_characters() =>
        Validation.AssertInvalid(Valid() with { Description = new string('d', 2001) }, nameof(CreateProductRequest.Description));

    [Fact]
    public void Category_is_required() =>
        Validation.AssertInvalid(Valid() with { CategoryId = null }, nameof(CreateProductRequest.CategoryId));

    [Theory]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public void Opening_stock_must_be_between_zero_and_one_million(int stock) =>
        Validation.AssertInvalid(Valid() with { InitialStock = stock }, nameof(CreateProductRequest.InitialStock));

    [Theory]
    [InlineData(-1_000_001)]
    [InlineData(1_000_001)]
    public void Stock_adjustments_are_bounded(int change) =>
        Validation.AssertInvalid(new AdjustStockRequest { QuantityChange = change }, nameof(AdjustStockRequest.QuantityChange));

    [Fact]
    public void Stock_adjustment_requires_a_value()
    {
        Validation.AssertInvalid(new AdjustStockRequest(), nameof(AdjustStockRequest.QuantityChange));
        Validation.AssertValid(new AdjustStockRequest { QuantityChange = -5 });
    }
}

public sealed class OrderRequestValidationTests
{
    private static CreateOrderRequest Valid(params CreateOrderItemRequest[] items) => new()
    {
        CustomerId = Guid.NewGuid(),
        Items = items.Length == 0 ? [Item(1)] : items
    };

    private static CreateOrderItemRequest Item(int? quantity) => new() { ProductId = Guid.NewGuid(), Quantity = quantity };

    [Fact]
    public void A_complete_request_is_valid() => Validation.AssertValid(Valid());

    [Fact]
    public void Customer_is_required() =>
        Validation.AssertInvalid(Valid() with { CustomerId = null }, nameof(CreateOrderRequest.CustomerId));

    [Fact]
    public void Orders_need_between_one_and_one_hundred_items()
    {
        Validation.AssertInvalid(Valid() with { Items = [] }, nameof(CreateOrderRequest.Items));
        Validation.AssertInvalid(
            Valid() with { Items = Enumerable.Range(0, 101).Select(_ => Item(1)).ToList() },
            nameof(CreateOrderRequest.Items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(10_001)]
    [InlineData(null)]
    public void Item_quantity_must_be_between_1_and_10000(int? quantity) =>
        Validation.AssertInvalid(Item(quantity), nameof(CreateOrderItemRequest.Quantity));

    [Fact]
    public void Notes_are_limited_to_1000_characters() =>
        Validation.AssertInvalid(Valid() with { Notes = new string('x', 1001) }, nameof(CreateOrderRequest.Notes));

    [Fact]
    public void Undefined_status_values_are_rejected()
    {
        Validation.AssertInvalid(new UpdateOrderStatusRequest { Status = (OrderStatus)99 }, nameof(UpdateOrderStatusRequest.Status));
        Validation.AssertInvalid(new UpdateOrderStatusRequest(), nameof(UpdateOrderStatusRequest.Status));
        Validation.AssertValid(new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled });
    }

    [Fact]
    public void List_date_range_must_not_be_reversed()
    {
        Validation.AssertInvalid(
            new OrderListQuery { From = new DateOnly(2026, 11, 30), To = new DateOnly(2026, 11, 1) },
            nameof(OrderListQuery.From));
        Validation.AssertValid(new OrderListQuery { From = new DateOnly(2026, 11, 1), To = new DateOnly(2026, 11, 1) });
    }

    [Fact]
    public void List_status_filter_rejects_undefined_values() =>
        Validation.AssertInvalid(new OrderListQuery { Status = (OrderStatus)42 }, nameof(OrderListQuery.Status));

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1.01")]
    public void Tax_rate_setting_must_be_a_fraction(string rate) =>
        Validation.AssertInvalid(
            new OrderSettings { TaxRate = decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture) },
            nameof(OrderSettings.TaxRate));
}

public sealed class CustomerAndCategoryRequestValidationTests
{
    private static SaveCustomerRequest Customer() => new()
    {
        FirstName = "Jordan",
        LastName = "Rivera",
        Email = "jordan@example.test",
        PhoneNumber = "+1 555 0101"
    };

    [Fact]
    public void A_complete_customer_is_valid() => Validation.AssertValid(Customer());

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public void Customer_email_must_be_valid(string email) =>
        Validation.AssertInvalid(Customer() with { Email = email }, nameof(SaveCustomerRequest.Email));

    [Fact]
    public void Customer_phone_must_look_like_a_phone_number() =>
        Validation.AssertInvalid(Customer() with { PhoneNumber = "call me maybe" }, nameof(SaveCustomerRequest.PhoneNumber));

    [Fact]
    public void Customer_fields_are_length_limited()
    {
        Validation.AssertInvalid(Customer() with { FirstName = new string('a', 101) }, nameof(SaveCustomerRequest.FirstName));
        Validation.AssertInvalid(Customer() with { Address = new string('a', 257) }, nameof(SaveCustomerRequest.Address));
        Validation.AssertInvalid(Customer() with { PhoneNumber = new string('1', 33) }, nameof(SaveCustomerRequest.PhoneNumber));
    }

    [Fact]
    public void Category_name_is_required_and_limited()
    {
        Validation.AssertValid(new SaveCategoryRequest { Name = "Peripherals" });
        Validation.AssertInvalid(new SaveCategoryRequest { Name = "" }, nameof(SaveCategoryRequest.Name));
        Validation.AssertInvalid(new SaveCategoryRequest { Name = new string('c', 101) }, nameof(SaveCategoryRequest.Name));
        Validation.AssertInvalid(
            new SaveCategoryRequest { Name = "Office", Description = new string('d', 501) },
            nameof(SaveCategoryRequest.Description));
    }

    [Fact]
    public void Status_change_requires_an_explicit_value()
    {
        Validation.AssertInvalid(new UpdateStatusRequest(), nameof(UpdateStatusRequest.IsActive));
        Validation.AssertValid(new UpdateStatusRequest { IsActive = false });
    }
}

public sealed class UserAndAuthRequestValidationTests
{
    [Fact]
    public void Role_updates_need_at_least_one_role_and_at_most_ten()
    {
        Validation.AssertInvalid(new UpdateUserRolesRequest { Roles = [] }, nameof(UpdateUserRolesRequest.Roles));
        Validation.AssertInvalid(
            new UpdateUserRolesRequest { Roles = Enumerable.Repeat("Staff", 11).ToList() },
            nameof(UpdateUserRolesRequest.Roles));
        Validation.AssertValid(new UpdateUserRolesRequest { Roles = ["Manager"] });
    }

    [Fact]
    public void Creating_a_user_needs_names_and_a_valid_email()
    {
        Validation.AssertValid(new CreateUserRequest { FirstName = "Sam", LastName = "Lee", Email = "sam@example.test" });
        Validation.AssertInvalid(new CreateUserRequest { FirstName = "", LastName = "Lee", Email = "sam@example.test" }, nameof(CreateUserRequest.FirstName));
        Validation.AssertInvalid(new CreateUserRequest { FirstName = "Sam", LastName = "Lee", Email = "nope" }, nameof(CreateUserRequest.Email));
    }

    [Fact]
    public void User_role_filter_is_length_limited() =>
        Validation.AssertInvalid(new UserListQuery { Role = new string('r', 257) }, nameof(UserListQuery.Role));

    [Fact]
    public void Login_requires_an_email_and_a_bounded_password()
    {
        Validation.AssertValid(new LoginRequest { Email = "a@example.test", Password = "x" });
        Validation.AssertInvalid(new LoginRequest { Email = "", Password = "x" }, nameof(LoginRequest.Email));
        Validation.AssertInvalid(new LoginRequest { Email = "a@example.test", Password = "" }, nameof(LoginRequest.Password));
        Validation.AssertInvalid(
            new LoginRequest { Email = "a@example.test", Password = new string('p', 129) },
            nameof(LoginRequest.Password));
    }

    [Fact]
    public void Password_change_requires_a_matching_confirmation_and_minimum_length()
    {
        Validation.AssertInvalid(
            new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "Long-Enough1!", ConfirmNewPassword = "Different1!" },
            nameof(ChangePasswordRequest.ConfirmNewPassword));
        Validation.AssertInvalid(
            new ChangePasswordRequest { CurrentPassword = "old", NewPassword = "Sh0rt!", ConfirmNewPassword = "Sh0rt!" },
            nameof(ChangePasswordRequest.NewPassword));
    }

    [Fact]
    public void Password_setup_token_is_bounded() =>
        Validation.AssertInvalid(
            new SetupPasswordRequest
            {
                Email = "a@example.test",
                Token = new string('t', 2049),
                NewPassword = "Long-Enough1!",
                ConfirmNewPassword = "Long-Enough1!"
            },
            nameof(SetupPasswordRequest.Token));
}

public sealed class DashboardQueryValidationTests
{
    [Fact]
    public void Sales_overview_needs_both_dates_in_order()
    {
        Validation.AssertInvalid(new SalesOverviewQuery { To = new DateOnly(2026, 11, 30) }, nameof(SalesOverviewQuery.From));
        Validation.AssertInvalid(
            new SalesOverviewQuery { From = new DateOnly(2026, 11, 30), To = new DateOnly(2026, 11, 1) },
            nameof(SalesOverviewQuery.From));
    }

    [Fact]
    public void Sales_overview_range_is_limited_to_731_days()
    {
        var from = new DateOnly(2025, 1, 1);

        Validation.AssertValid(new SalesOverviewQuery { From = from, To = from.AddDays(SalesOverviewQuery.MaxRangeDays - 1) });
        Validation.AssertInvalid(
            new SalesOverviewQuery { From = from, To = from.AddDays(SalesOverviewQuery.MaxRangeDays) },
            nameof(SalesOverviewQuery.To));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void Recent_orders_and_top_products_limits_are_bounded(int limit)
    {
        Validation.AssertInvalid(new RecentOrdersQuery { Limit = limit }, nameof(RecentOrdersQuery.Limit));
        Validation.AssertInvalid(new TopProductsQuery { Limit = limit }, nameof(TopProductsQuery.Limit));
    }

    [Fact]
    public void Top_products_rank_must_be_revenue_or_quantity()
    {
        Validation.AssertValid(new TopProductsQuery { RankBy = "quantity" });
        Validation.AssertInvalid(new TopProductsQuery { RankBy = "profit" }, nameof(TopProductsQuery.RankBy));
    }
}
