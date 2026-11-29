using AdminFlow.Domain.Enums;

namespace AdminFlow.Domain.Tests.Enums;

public sealed class OrderStatusTests
{
    [Fact]
    public void Order_status_has_the_expected_lifecycle_values()
    {
        string[] expected = ["Pending", "Confirmed", "Processing", "Shipped", "Delivered", "Cancelled"];

        Assert.Equal(expected, Enum.GetNames<OrderStatus>());
    }

    [Theory]
    [InlineData("Shipped", OrderStatus.Shipped)]
    [InlineData("cancelled", OrderStatus.Cancelled)]
    public void Order_status_round_trips_through_its_string_form(string text, OrderStatus expected)
    {
        Assert.True(Enum.TryParse<OrderStatus>(text, ignoreCase: true, out var parsed));
        Assert.Equal(expected, parsed);
        Assert.Equal(expected.ToString(), parsed.ToString());
    }

    [Fact]
    public void Default_value_is_pending() => Assert.Equal(OrderStatus.Pending, default(OrderStatus));
}
