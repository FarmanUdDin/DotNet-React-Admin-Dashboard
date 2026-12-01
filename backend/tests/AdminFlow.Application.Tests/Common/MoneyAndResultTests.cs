using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Common.Validation;
using AdminFlow.Application.Features.Products;
using AdminFlow.Application.Tests.Support;

namespace AdminFlow.Application.Tests.Common;

public sealed class MoneyAttributeTests
{
    private static CreateProductRequest WithPrice(decimal? price) => new()
    {
        Name = "Keyboard",
        Sku = "KB-1",
        CategoryId = Guid.NewGuid(),
        Price = price
    };

    [Theory]
    [InlineData("0")]
    [InlineData("0.01")]
    [InlineData("19.99")]
    [InlineData("1000000")]
    [InlineData("9999999999999999.99")] // the largest decimal(18,2) value
    public void Non_negative_amounts_with_at_most_two_decimals_fit_decimal_18_2(string price) =>
        Validation.AssertValid(WithPrice(decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("-0.01")]
    [InlineData("-100")]
    [InlineData("1.005")]
    [InlineData("0.001")]
    [InlineData("10000000000000000.00")] // 17 integer digits overflows decimal(18,2)
    public void Negative_too_precise_or_too_large_amounts_are_rejected(string price) =>
        Validation.AssertInvalid(WithPrice(decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)), "Price");

    [Fact]
    public void Missing_price_is_rejected_by_required() =>
        Validation.AssertInvalid(WithPrice(null), "Price");

    [Fact]
    public void Non_decimal_values_are_rejected()
    {
        var attribute = new MoneyAttribute();
        var context = new System.ComponentModel.DataAnnotations.ValidationContext(new object()) { MemberName = "Price", DisplayName = "Price" };

        var floating = attribute.GetValidationResult(12.5d, context);

        Assert.NotNull(floating);
        Assert.Contains("must be a decimal amount", floating.ErrorMessage);
        Assert.Null(attribute.GetValidationResult(null, context));
    }

    [Fact]
    public void Trailing_zeros_do_not_count_as_extra_precision() =>
        Validation.AssertValid(WithPrice(12.5000m));
}

public sealed class ResultTests
{
    [Fact]
    public void Success_carries_the_value_and_no_error()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Failure_carries_the_error_and_refuses_to_expose_a_value()
    {
        Result<int> result = ProductErrors.DuplicateSku;

        Assert.False(result.IsSuccess);
        Assert.Equal("product.duplicate_sku", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Non_generic_result_converts_from_an_error()
    {
        Result result = CommonErrors.ConcurrencyConflict;

        Assert.False(result.IsSuccess);
        Assert.True(Result.Success().IsSuccess);
    }

    [Theory]
    [InlineData("Product", "product.not_found", "The product was not found.")]
    [InlineData("Customer", "customer.not_found", "The customer was not found.")]
    public void Not_found_errors_have_stable_codes(string resource, string code, string message)
    {
        var error = CommonErrors.NotFound(resource);

        Assert.Equal(code, error.Code);
        Assert.Equal(message, error.Message);
        Assert.Equal(ErrorType.NotFound, error.Type);
    }

    [Fact]
    public void Validation_errors_name_the_offending_field()
    {
        var error = CommonErrors.Validation("CategoryId", "Bad category.");

        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(["Bad category."], error.ValidationErrors!["CategoryId"]);
    }

    [Fact]
    public void Insufficient_stock_messages_report_the_available_quantity()
    {
        Assert.Contains("only 3 units", ProductErrors.InsufficientStock(3).Message);
        Assert.Equal("product.insufficient_stock", ProductErrors.InsufficientStock(3).Code);
    }
}
