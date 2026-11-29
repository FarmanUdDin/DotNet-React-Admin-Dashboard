using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Identity;
using AdminFlow.Infrastructure.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Tests.Persistence;

/// <summary>
/// Exercises database-enforced constraints against SQLite in-memory.
/// </summary>
public sealed class RelationalConstraintTests : IDisposable
{
    private static readonly DateTime OrderDate = new(2026, 2, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Product_sku_must_be_unique()
    {
        await using var context = _database.CreateContext();
        var category = new Category("Hardware");
        context.Categories.Add(category);
        await context.SaveChangesAsync();

        context.Products.Add(new Product("Mouse", "SKU-1", 10m, 1, category.Id));
        context.Products.Add(new Product("Other mouse", "sku-1", 12m, 1, category.Id));

        await AssertConstraintViolationAsync(context, "UNIQUE");
    }

    [Fact]
    public async Task Category_name_must_be_unique()
    {
        await using var context = _database.CreateContext();
        context.Categories.Add(new Category("Hardware"));
        context.Categories.Add(new Category("Hardware"));

        await AssertConstraintViolationAsync(context, "UNIQUE");
    }

    [Fact]
    public async Task Order_number_must_be_unique()
    {
        await using var context = _database.CreateContext();
        var customer = new Customer("Ada", "Lovelace", "ada@example.com");
        context.Customers.Add(customer);
        await context.SaveChangesAsync();

        context.Orders.Add(new Order("ORD-1", customer.Id, OrderDate));
        context.Orders.Add(new Order("ord-1", customer.Id, OrderDate));

        await AssertConstraintViolationAsync(context, "UNIQUE");
    }

    [Fact]
    public async Task Refresh_token_hash_is_required_by_the_database()
    {
        await using var context = _database.CreateContext();
        var user = new ApplicationUser { UserName = "user@example.com", Email = "user@example.com", FirstName = "U", LastName = "Ser" };
        context.Users.Add(user);
        await context.SaveChangesAsync();

        // The domain cannot construct a token without a hash, so bypass it with raw SQL.
        var exception = await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO RefreshTokens (Id, UserId, TokenHash, ExpiresAt, CreatedAt) VALUES ({Guid.NewGuid().ToString().ToUpperInvariant()}, {user.Id.ToString().ToUpperInvariant()}, {null}, {"2026-12-01 00:00:00"}, {"2026-11-01 00:00:00"})",
            CancellationToken.None));

        Assert.Contains("NOT NULL", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Stock_quantity_cannot_be_negative_in_the_database()
    {
        await using var context = _database.CreateContext();
        var category = new Category("Hardware");
        context.Categories.Add(category);
        context.Products.Add(new Product("Mouse", "SKU-1", 10m, 1, category.Id));
        await context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync(
            "UPDATE Products SET StockQuantity = -1", CancellationToken.None));

        Assert.Contains("CHECK", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Category_with_products_cannot_be_deleted()
    {
        Guid categoryId;
        await using (var setup = _database.CreateContext())
        {
            var category = new Category("Hardware");
            setup.Categories.Add(category);
            setup.Products.Add(new Product("Mouse", "SKU-1", 10m, 1, category.Id));
            await setup.SaveChangesAsync();
            categoryId = category.Id;
        }

        await using var context = _database.CreateContext();
        var stored = await context.Categories.SingleAsync(c => c.Id == categoryId, CancellationToken.None);
        context.Categories.Remove(stored);

        await AssertConstraintViolationAsync(context, "FOREIGN KEY");
    }

    [Fact]
    public async Task Order_items_keep_their_purchase_price_after_the_product_price_changes()
    {
        Guid orderId;
        Guid productId;
        await using (var setup = _database.CreateContext())
        {
            var category = new Category("Hardware");
            var customer = new Customer("Ada", "Lovelace", "ada@example.com");
            setup.AddRange(category, customer);
            await setup.SaveChangesAsync();

            var product = new Product("Mouse", "SKU-1", 25m, 10, category.Id);
            setup.Products.Add(product);
            await setup.SaveChangesAsync();

            var order = new Order("ORD-1", customer.Id, OrderDate);
            order.AddItem(product, 2);
            setup.Orders.Add(order);
            await setup.SaveChangesAsync();

            orderId = order.Id;
            productId = product.Id;
        }

        await using (var update = _database.CreateContext())
        {
            var product = await update.Products.SingleAsync(p => p.Id == productId, CancellationToken.None);
            product.ChangePrice(99m);
            await update.SaveChangesAsync();
        }

        await using var context = _database.CreateContext();
        var stored = await context.Orders.Include(o => o.Items)
            .SingleAsync(o => o.Id == orderId, CancellationToken.None);

        var item = Assert.Single(stored.Items);
        Assert.Equal(25m, item.UnitPrice);
        Assert.Equal(50m, item.LineTotal);
        Assert.Equal(50m, stored.TotalAmount);
    }

    private static async Task AssertConstraintViolationAsync(DbContext context, string expectedSqliteMessage)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Contains(expectedSqliteMessage, exception.InnerException?.Message, StringComparison.OrdinalIgnoreCase);
    }
}
