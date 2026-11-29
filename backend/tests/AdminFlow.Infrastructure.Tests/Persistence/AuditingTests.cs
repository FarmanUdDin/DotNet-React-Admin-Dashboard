using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Tests.Persistence;

public sealed class AuditingTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task CreatedAt_and_UpdatedAt_are_set_on_insert_and_returned_as_utc()
    {
        var expected = _database.Clock.GetUtcNow().UtcDateTime;
        Guid id;

        await using (var context = _database.CreateContext())
        {
            var category = new Category("Hardware");
            context.Categories.Add(category);
            await context.SaveChangesAsync();
            id = category.Id;
        }

        await using var read = _database.CreateContext();
        var stored = await read.Categories.SingleAsync(c => c.Id == id);

        Assert.Equal(expected, stored.CreatedAt);
        Assert.Equal(expected, stored.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, stored.UpdatedAt.Kind);
    }

    [Fact]
    public async Task UpdatedAt_changes_on_update_and_CreatedAt_is_never_overwritten()
    {
        var createdAt = _database.Clock.GetUtcNow().UtcDateTime;
        Guid id;

        await using (var context = _database.CreateContext())
        {
            var category = new Category("Hardware");
            context.Categories.Add(category);
            await context.SaveChangesAsync();
            id = category.Id;
        }

        _database.Clock.Advance(TimeSpan.FromHours(3));
        var updatedAt = _database.Clock.GetUtcNow().UtcDateTime;

        await using (var context = _database.CreateContext())
        {
            var category = await context.Categories.SingleAsync(c => c.Id == id);
            category.UpdateDetails("Computer hardware", "Keyboards, mice and more");

            // Even an explicit attempt to change CreatedAt is ignored.
            context.Entry(category).Property(c => c.CreatedAt).CurrentValue = DateTime.UnixEpoch;

            await context.SaveChangesAsync();
        }

        await using var read = _database.CreateContext();
        var stored = await read.Categories.SingleAsync(c => c.Id == id);

        Assert.Equal("Computer hardware", stored.Name);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Equal(updatedAt, stored.UpdatedAt);
    }

    [Fact]
    public async Task Refresh_token_CreatedAt_is_populated_automatically()
    {
        var expected = _database.Clock.GetUtcNow().UtcDateTime;

        await using var context = _database.CreateContext();
        var user = new Identity.ApplicationUser { UserName = "a@example.com", Email = "a@example.com", FirstName = "A", LastName = "B" };
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var token = new RefreshToken(user.Id, "hash", expected.AddDays(7), Guid.NewGuid());
        context.RefreshTokens.Add(token);
        await context.SaveChangesAsync();

        Assert.Equal(expected, token.CreatedAt);
        Assert.Equal(expected, user.CreatedAt);
    }
}
