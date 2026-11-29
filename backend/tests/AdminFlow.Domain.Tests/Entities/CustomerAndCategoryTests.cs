using AdminFlow.Domain.Entities;

namespace AdminFlow.Domain.Tests.Entities;

public sealed class CustomerAndCategoryTests
{
    [Fact]
    public void Customer_is_initialised_active_with_trimmed_values()
    {
        var customer = new Customer("  Ada ", " Lovelace ", " ada@example.com ", phoneNumber: "  ", city: " London ");

        Assert.Equal("Ada", customer.FirstName);
        Assert.Equal("Lovelace", customer.LastName);
        Assert.Equal("ada@example.com", customer.Email);
        Assert.Equal("Ada Lovelace", customer.FullName);
        Assert.Null(customer.PhoneNumber);
        Assert.Equal("London", customer.City);
        Assert.True(customer.IsActive);
        Assert.Empty(customer.Orders);
        Assert.Equal(Guid.Empty, customer.Id);
    }

    [Theory]
    [InlineData("", "Lovelace", "ada@example.com")]
    [InlineData("Ada", " ", "ada@example.com")]
    [InlineData("Ada", "Lovelace", "")]
    public void Customer_requires_names_and_email(string firstName, string lastName, string email) =>
        Assert.ThrowsAny<ArgumentException>(() => new Customer(firstName, lastName, email));

    [Fact]
    public void Customer_can_be_deactivated_and_reactivated()
    {
        var customer = new Customer("Ada", "Lovelace", "ada@example.com");

        customer.Deactivate();
        Assert.False(customer.IsActive);

        customer.Activate();
        Assert.True(customer.IsActive);
    }

    [Fact]
    public void Category_is_initialised_active_and_requires_a_name()
    {
        var category = new Category(" Electronics ", "  ");

        Assert.Equal("Electronics", category.Name);
        Assert.Null(category.Description);
        Assert.True(category.IsActive);
        Assert.Empty(category.Products);

        Assert.ThrowsAny<ArgumentException>(() => new Category(" "));
    }
}
