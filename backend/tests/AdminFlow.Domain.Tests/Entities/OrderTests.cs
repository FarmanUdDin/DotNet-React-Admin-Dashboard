using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Domain.Exceptions;

namespace AdminFlow.Domain.Tests.Entities;

public sealed class OrderTests
{
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly DateTime OrderDate = new(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);

    private static Product NewProduct(decimal price = 10m, string sku = "SKU-1") =>
        new("Product", sku, price, 100, Guid.NewGuid());

    private static Order NewOrder() => new(" ord-2026-0001 ", CustomerId, OrderDate);

    [Fact]
    public void New_order_is_pending_with_zero_totals()
    {
        var order = NewOrder();

        Assert.Equal("ORD-2026-0001", order.OrderNumber);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(OrderDate, order.OrderDate);
        Assert.Equal(0m, order.Subtotal);
        Assert.Equal(0m, order.Tax);
        Assert.Equal(0m, order.TotalAmount);
        Assert.Empty(order.Items);
    }

    [Fact]
    public void Order_date_must_be_utc() =>
        Assert.Throws<ArgumentException>(() =>
            new Order("ORD-1", CustomerId, DateTime.SpecifyKind(OrderDate, DateTimeKind.Local)));

    [Fact]
    public void Order_requires_a_customer() =>
        Assert.Throws<ArgumentException>(() => new Order("ORD-1", Guid.Empty, OrderDate));

    [Fact]
    public void Adding_items_calculates_line_totals_subtotal_tax_and_total()
    {
        var order = NewOrder();

        order.AddItem(NewProduct(12.50m, "A"), 2);
        order.AddItem(NewProduct(5.25m, "B"), 4);
        order.SetTax(4.40m);

        Assert.Equal(2, order.Items.Count);
        Assert.Equal(25.00m, order.Items.First().LineTotal);
        Assert.Equal(46.00m, order.Subtotal);
        Assert.Equal(50.40m, order.TotalAmount);
    }

    [Fact]
    public void Unit_price_is_a_snapshot_and_ignores_later_price_changes()
    {
        var product = NewProduct(price: 20m);
        var order = NewOrder();
        var item = order.AddItem(product, 3);

        product.ChangePrice(35m);

        Assert.Equal(20m, item.UnitPrice);
        Assert.Equal(60m, item.LineTotal);
        Assert.Equal(60m, order.Subtotal);
    }

    [Fact]
    public void Adding_the_same_product_at_the_same_price_increases_quantity()
    {
        var product = NewProduct(price: 3m);
        var order = NewOrder();

        order.AddItem(product, 1);
        order.AddItem(product, 2);

        var item = Assert.Single(order.Items);
        Assert.Equal(3, item.Quantity);
        Assert.Equal(9m, order.TotalAmount);
    }

    [Fact]
    public void Inactive_products_and_non_positive_quantities_are_rejected()
    {
        var order = NewOrder();
        var inactive = NewProduct();
        inactive.Deactivate();

        Assert.Throws<DomainException>(() => order.AddItem(inactive, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => order.AddItem(NewProduct(), 0));
    }

    [Fact]
    public void Only_pending_orders_can_be_edited()
    {
        var order = NewOrder();
        order.ChangeStatus(OrderStatus.Confirmed);

        Assert.Throws<DomainException>(() => order.AddItem(NewProduct(), 1));
        Assert.Throws<DomainException>(() => order.SetTax(1m));
    }

    [Fact]
    public void Undefined_status_values_are_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewOrder().ChangeStatus((OrderStatus)42));

    [Fact]
    public void The_happy_path_runs_from_pending_to_delivered()
    {
        var order = NewOrder();

        order.ChangeStatus(OrderStatus.Confirmed);
        order.ChangeStatus(OrderStatus.Processing);
        order.ChangeStatus(OrderStatus.Shipped);
        order.ChangeStatus(OrderStatus.Delivered);

        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Empty(order.AllowedTransitions);
    }

    public static TheoryData<OrderStatus, OrderStatus, bool> TransitionMatrix()
    {
        var allowed = new HashSet<(OrderStatus, OrderStatus)>
        {
            (OrderStatus.Pending, OrderStatus.Confirmed), (OrderStatus.Pending, OrderStatus.Cancelled),
            (OrderStatus.Confirmed, OrderStatus.Processing), (OrderStatus.Confirmed, OrderStatus.Cancelled),
            (OrderStatus.Processing, OrderStatus.Shipped), (OrderStatus.Processing, OrderStatus.Cancelled),
            (OrderStatus.Shipped, OrderStatus.Delivered)
        };

        var data = new TheoryData<OrderStatus, OrderStatus, bool>();
        foreach (var from in Enum.GetValues<OrderStatus>())
        {
            foreach (var to in Enum.GetValues<OrderStatus>())
            {
                data.Add(from, to, allowed.Contains((from, to)));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(TransitionMatrix))]
    public void Only_defined_transitions_are_allowed(OrderStatus from, OrderStatus to, bool expected)
    {
        Assert.Equal(expected, Order.AllowedTransitionsFrom(from).Contains(to));
    }

    [Theory]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Orders_cannot_be_cancelled_after_shipment(OrderStatus shippedOrLater)
    {
        var order = NewOrder();
        foreach (var step in new[] { OrderStatus.Confirmed, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered })
        {
            order.ChangeStatus(step);
            if (step == shippedOrLater)
            {
                break;
            }
        }

        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Cancelled));
    }

    [Fact]
    public void Cancelled_orders_are_final_and_cannot_be_cancelled_twice()
    {
        var order = NewOrder();
        order.ChangeStatus(OrderStatus.Cancelled);

        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Cancelled));
        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Confirmed));
    }

    [Fact]
    public void Skipping_steps_is_rejected()
    {
        Assert.Throws<DomainException>(() => NewOrder().ChangeStatus(OrderStatus.Shipped));
        Assert.Throws<DomainException>(() => NewOrder().ChangeStatus(OrderStatus.Pending));
    }

    [Theory]
    [InlineData("100.00", "0.10", "10.00", "110.00")]
    [InlineData("19.99", "0.08", "1.60", "21.59")]   // 1.5992 -> 1.60
    [InlineData("0.25", "0.10", "0.03", "0.28")]     // 0.025 midpoint -> away from zero
    [InlineData("33.33", "0", "0.00", "33.33")]
    public void Tax_is_calculated_on_the_subtotal_with_commercial_rounding(
        string price, string rate, string expectedTax, string expectedTotal)
    {
        var order = NewOrder();
        order.AddItem(NewProduct(decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)), 1);

        order.ApplyTaxRate(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(decimal.Parse(expectedTax, System.Globalization.CultureInfo.InvariantCulture), order.Tax);
        Assert.Equal(decimal.Parse(expectedTotal, System.Globalization.CultureInfo.InvariantCulture), order.TotalAmount);
        Assert.Equal(order.Subtotal + order.Tax, order.TotalAmount);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1.01")]
    public void Tax_rate_must_be_a_fraction(string rate) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NewOrder().ApplyTaxRate(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Revenue_statuses_exclude_pending_and_cancelled()
    {
        Assert.DoesNotContain(OrderStatus.Pending, Order.RevenueStatuses);
        Assert.DoesNotContain(OrderStatus.Cancelled, Order.RevenueStatuses);
        Assert.Contains(OrderStatus.Delivered, Order.RevenueStatuses);
    }
}
