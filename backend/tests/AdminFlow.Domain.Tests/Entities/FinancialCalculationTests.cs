using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Tests.Entities;

/// <summary>
/// Money is <see cref="decimal"/> end to end: line totals, subtotals, tax and totals are exact,
/// and only tax is rounded (once per order, to cents, midpoints away from zero).
/// </summary>
public sealed class FinancialCalculationTests
{
    private static readonly DateTime OrderDate = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static Order NewOrder() => new("ORD-FIN-1", Guid.NewGuid(), OrderDate);

    private static Product Product(decimal price, string sku = "P-1", int stock = 1_000_000) =>
        new("Product " + sku, sku, price, stock, Guid.NewGuid());

    [Theory]
    [InlineData("0.10", 3, "0.30")]       // 0.1 * 3 is exactly 0.30 in decimal (0.30000000000000004 in binary floating point)
    [InlineData("19.99", 7, "139.93")]
    [InlineData("0.01", 10000, "100.00")]
    [InlineData("9999999.99", 10000, "99999999900.00")]
    public void Line_total_is_unit_price_times_quantity_exactly(string price, int quantity, string expected)
    {
        var order = NewOrder();

        var item = order.AddItem(Product(D(price)), quantity);

        Assert.Equal(D(expected), item.LineTotal);
        Assert.Equal(D(expected), order.Subtotal);
    }

    [Fact]
    public void Subtotal_is_the_exact_sum_of_many_lines()
    {
        var order = NewOrder();

        // Ten lines of 0.10 + 0.20: a classic floating-point drift case.
        for (var i = 0; i < 10; i++)
        {
            order.AddItem(Product(0.10m, $"A{i}"), 1);
            order.AddItem(Product(0.20m, $"B{i}"), 1);
        }

        Assert.Equal(20, order.Items.Count);
        Assert.Equal(3.00m, order.Subtotal);
        Assert.Equal(3.00m, order.TotalAmount);
    }

    [Theory]
    // subtotal, rate, expected tax: midpoints round away from zero, never to even.
    [InlineData("0.25", "0.10", "0.03")]   // 0.025 -> 0.03 (banker's rounding would give 0.02)
    [InlineData("0.15", "0.10", "0.02")]   // 0.015 -> 0.02
    [InlineData("10.05", "0.10", "1.01")]  // 1.005 -> 1.01
    [InlineData("33.33", "0.07", "2.33")]  // 2.3331 -> 2.33
    [InlineData("99.99", "0.20", "20.00")] // 19.998 -> 20.00
    [InlineData("50.00", "0", "0.00")]
    [InlineData("50.00", "1", "50.00")]
    public void Tax_is_rounded_once_to_cents_with_commercial_rounding(string subtotal, string rate, string expectedTax)
    {
        var order = NewOrder();
        order.AddItem(Product(D(subtotal)), 1);

        order.ApplyTaxRate(D(rate));

        Assert.Equal(D(expectedTax), order.Tax);
        Assert.Equal(D(subtotal) + D(expectedTax), order.TotalAmount);
    }

    [Fact]
    public void Tax_is_computed_on_the_order_subtotal_not_per_line()
    {
        var order = NewOrder();

        // Per-line rounding would give 3 x round(0.015) = 3 x 0.02 = 0.06.
        order.AddItem(Product(0.15m, "A"), 1);
        order.AddItem(Product(0.15m, "B"), 1);
        order.AddItem(Product(0.15m, "C"), 1);
        order.ApplyTaxRate(0.10m);

        Assert.Equal(0.45m, order.Subtotal);
        Assert.Equal(0.05m, order.Tax); // round(0.045) away from zero
        Assert.Equal(0.50m, order.TotalAmount);
    }

    [Fact]
    public void Total_is_subtotal_plus_tax_and_stays_consistent_when_items_are_added_later()
    {
        var order = NewOrder();
        order.SetTax(1.00m);
        order.AddItem(Product(12.34m, "A"), 2);
        order.AddItem(Product(0.66m, "B"), 3);

        Assert.Equal(26.66m, order.Subtotal);
        Assert.Equal(27.66m, order.TotalAmount);
    }

    [Fact]
    public void Merged_lines_keep_an_exact_line_total()
    {
        var product = Product(0.33m);
        var order = NewOrder();

        order.AddItem(product, 1);
        order.AddItem(product, 2);

        var line = Assert.Single(order.Items);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(0.99m, line.LineTotal);
    }

    [Fact]
    public void A_price_change_between_additions_creates_a_separate_line_at_the_new_price()
    {
        var product = Product(10.00m);
        var order = NewOrder();

        order.AddItem(product, 1);
        product.ChangePrice(12.50m);
        order.AddItem(product, 2);

        Assert.Equal(2, order.Items.Count);
        Assert.Equal([10.00m, 12.50m], order.Items.Select(i => i.UnitPrice).Order().ToArray());
        Assert.Equal(35.00m, order.Subtotal);
    }

    [Fact]
    public void Snapshots_survive_later_price_changes_and_deactivation()
    {
        var product = Product(49.99m);
        var order = NewOrder();
        var item = order.AddItem(product, 2);

        product.ChangePrice(1.00m);
        product.Deactivate();

        Assert.Equal(49.99m, item.UnitPrice);
        Assert.Equal(99.98m, item.LineTotal);
        Assert.Equal(99.98m, order.Subtotal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Zero_and_negative_quantities_are_rejected_and_leave_totals_unchanged(int quantity)
    {
        var order = NewOrder();
        order.AddItem(Product(5m, "A"), 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => order.AddItem(Product(5m, "B"), quantity));
        Assert.Single(order.Items);
        Assert.Equal(5m, order.Subtotal);
    }

    [Fact]
    public void Negative_tax_is_rejected()
    {
        var order = NewOrder();

        Assert.Throws<ArgumentOutOfRangeException>(() => order.SetTax(-0.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() => order.ApplyTaxRate(-0.01m));
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Cancelled)]
    public void Totals_are_frozen_once_the_order_leaves_pending(OrderStatus status)
    {
        var order = NewOrder();
        order.AddItem(Product(10m, "A"), 1);
        order.ChangeStatus(status);

        Assert.Throws<DomainException>(() => order.AddItem(Product(10m, "B"), 1));
        Assert.Throws<DomainException>(() => order.SetTax(1m));
        Assert.Equal(10m, order.TotalAmount);
    }

    [Theory]
    [InlineData("0.001")]
    [InlineData("10.999")]
    [InlineData("-0.01")]
    public void Product_prices_must_be_non_negative_whole_cents(string price)
    {
        var product = Product(1m);

        Assert.ThrowsAny<ArgumentException>(() => product.ChangePrice(D(price)));
        Assert.Equal(1m, product.Price);
    }

    private static decimal D(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
