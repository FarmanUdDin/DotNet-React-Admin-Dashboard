using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AdminFlow.Infrastructure.Tests.Persistence;

/// <summary>
/// Verifies the SQL Server model (the one migrations are generated from) without
/// needing a database connection.
/// </summary>
public sealed class ModelConfigurationTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public ModelConfigurationTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True")
            .Options;

        _context = new ApplicationDbContext(options, TimeProvider.System);
    }

    private IModel Model => _context.Model;

    public void Dispose() => _context.Dispose();

    [Fact]
    public void Migrations_are_in_sync_with_the_model() =>
        Assert.False(_context.Database.HasPendingModelChanges(),
            "The model has changes not captured in a migration. Run 'dotnet ef migrations add'.");

    [Theory]
    [InlineData(typeof(Customer), "Customers")]
    [InlineData(typeof(Category), "Categories")]
    [InlineData(typeof(Product), "Products")]
    [InlineData(typeof(Order), "Orders")]
    [InlineData(typeof(OrderItem), "OrderItems")]
    [InlineData(typeof(RefreshToken), "RefreshTokens")]
    [InlineData(typeof(ApplicationUser), "Users")]
    [InlineData(typeof(ApplicationRole), "Roles")]
    public void Entities_map_to_explicit_tables_with_guid_keys(Type clrType, string table)
    {
        var entity = Model.FindEntityType(clrType)!;

        Assert.Equal(table, entity.GetTableName());
        var key = Assert.Single(entity.FindPrimaryKey()!.Properties);
        Assert.Equal(typeof(Guid), key.ClrType);
    }

    [Theory]
    [InlineData(typeof(Product), nameof(Product.Price))]
    [InlineData(typeof(Order), nameof(Order.Subtotal))]
    [InlineData(typeof(Order), nameof(Order.Tax))]
    [InlineData(typeof(Order), nameof(Order.TotalAmount))]
    [InlineData(typeof(OrderItem), nameof(OrderItem.UnitPrice))]
    [InlineData(typeof(OrderItem), nameof(OrderItem.LineTotal))]
    public void Monetary_fields_use_decimal_18_2(Type clrType, string propertyName)
    {
        var property = Model.FindEntityType(clrType)!.FindProperty(propertyName)!;

        Assert.Equal(18, property.GetPrecision());
        Assert.Equal(2, property.GetScale());
        Assert.Equal("decimal(18,2)", property.GetColumnType());
    }

    [Theory]
    [InlineData(typeof(Product), nameof(Product.Sku))]
    [InlineData(typeof(Category), nameof(Category.Name))]
    [InlineData(typeof(Order), nameof(Order.OrderNumber))]
    [InlineData(typeof(RefreshToken), nameof(RefreshToken.TokenHash))]
    public void Business_keys_have_unique_indexes(Type clrType, string propertyName)
    {
        var entity = Model.FindEntityType(clrType)!;
        var index = entity.GetIndexes().Single(i => i.Properties.Count == 1 && i.Properties[0].Name == propertyName);

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Customer_email_is_indexed_but_not_unique()
    {
        var index = Model.FindEntityType(typeof(Customer))!.GetIndexes()
            .Single(i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(Customer.Email));

        Assert.False(index.IsUnique);
    }

    [Fact]
    public void User_email_is_unique()
    {
        var index = Model.FindEntityType(typeof(ApplicationUser))!.GetIndexes()
            .Single(i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(ApplicationUser.NormalizedEmail));

        Assert.True(index.IsUnique);
    }

    [Theory]
    [InlineData(typeof(Product), typeof(Category), DeleteBehavior.Restrict)]
    [InlineData(typeof(Order), typeof(Customer), DeleteBehavior.Restrict)]
    [InlineData(typeof(OrderItem), typeof(Product), DeleteBehavior.Restrict)]
    [InlineData(typeof(OrderItem), typeof(Order), DeleteBehavior.Cascade)]
    [InlineData(typeof(RefreshToken), typeof(ApplicationUser), DeleteBehavior.Cascade)]
    public void Relationships_use_deliberate_delete_behaviour(Type dependent, Type principal, DeleteBehavior expected)
    {
        var foreignKey = Model.FindEntityType(dependent)!.GetForeignKeys()
            .Single(fk => fk.PrincipalEntityType.ClrType == principal);

        Assert.Equal(expected, foreignKey.DeleteBehavior);
        Assert.True(foreignKey.IsRequired);
    }

    [Fact]
    public void Refresh_token_hash_is_required_and_bounded()
    {
        var property = Model.FindEntityType(typeof(RefreshToken))!.FindProperty(nameof(RefreshToken.TokenHash))!;

        Assert.False(property.IsNullable);
        Assert.Equal(128, property.GetMaxLength());
    }

    [Fact]
    public void Order_status_is_stored_as_text()
    {
        var property = Model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.Status))!;

        Assert.Equal(typeof(string), property.GetTypeMapping().Converter?.ProviderClrType);
    }
}
