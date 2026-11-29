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

    [Theory]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled)]
    public void Delivered_and_cancelled_orders_are_final(OrderStatus finalStatus)
    {
        var order = NewOrder();
        order.ChangeStatus(finalStatus);

        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Processing));
    }

    [Fact]
    public void Undefined_status_values_are_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewOrder().ChangeStatus((OrderStatus)42));
}
