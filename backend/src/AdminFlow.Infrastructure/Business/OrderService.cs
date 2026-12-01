using System.Linq.Expressions;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Common.Validation;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Domain.Entities;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Querying;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Business;

/// <summary>
/// Order use cases. Creation and cancellation are single database transactions; stock is
/// changed only through atomic conditional UPDATE statements, never by writing a value that was
/// read earlier.
/// </summary>
internal sealed partial class OrderService(
    ApplicationDbContext dbContext,
    IOptions<OrderSettings> orderSettings,
    TimeProvider timeProvider,
    ILogger<OrderService> logger) : IOrderService
{
    private const int MaxOrderNumberAttempts = 3;

    private static readonly Dictionary<string, Expression<Func<Order, object?>>> SortKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["orderDate"] = o => o.OrderDate,
            ["orderNumber"] = o => o.OrderNumber,
            ["totalAmount"] = o => o.TotalAmount,
            ["status"] = o => o.Status
        };

    private static readonly Expression<Func<Order, OrderSummaryResponse>> ToSummary = o => new OrderSummaryResponse(
        o.Id, o.OrderNumber, o.CustomerId, o.Customer!.FirstName + " " + o.Customer.LastName,
        o.OrderDate, o.Status, o.Items.Count(), o.TotalAmount);

    private static readonly Expression<Func<OrderItem, OrderItemResponse>> ToItem = i => new OrderItemResponse(
        i.Id, i.ProductId, i.Product!.Name, i.Product.Sku, i.Quantity, i.UnitPrice, i.LineTotal);

    /// <summary>Lists orders with all filters applied in the database (also used for a customer's orders).</summary>
    public Task<PagedResult<OrderSummaryResponse>> ListAsync(OrderListQuery query, CancellationToken cancellationToken)
    {
        var orders = dbContext.Orders.AsNoTracking();

        if (query.SearchTerm is { } term)
        {
            var pattern = QueryExtensions.ContainsPattern(term);
            orders = orders.Where(o =>
                EF.Functions.Like(o.OrderNumber, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(o.Customer!.FirstName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(o.Customer!.LastName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(o.Customer!.Email, pattern, QueryExtensions.LikeEscape));
        }

        if (query.Status is { } status)
        {
            orders = orders.Where(o => o.Status == status);
        }

        if (query.CustomerId is { } customerId)
        {
            orders = orders.Where(o => o.CustomerId == customerId);
        }

        if (query.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderDate >= start);
        }

        if (query.To is { } to)
        {
            var endExclusive = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderDate < endExclusive);
        }

        return orders
            .OrderByKey(query.SortBy, descending: query.SortBy is null || query.IsDescending, SortKeys, "orderDate", o => o.Id)
            .Select(ToSummary)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<Result<OrderDetailsResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                Customer = new OrderCustomerResponse(o.CustomerId, o.Customer!.FirstName, o.Customer.LastName, o.Customer.Email),
                o.OrderDate,
                o.Status,
                o.Subtotal,
                o.Tax,
                o.TotalAmount,
                o.Notes,
                Items = o.Items.AsQueryable().OrderBy(i => i.Product!.Name).Select(ToItem).ToList(),
                o.CreatedAt,
                o.UpdatedAt
            })
            .AsSplitQuery()
            .SingleOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        return new OrderDetailsResponse(
            order.Id, order.OrderNumber, order.Customer, order.OrderDate, order.Status,
            Order.AllowedTransitionsFrom(order.Status), order.Subtotal, order.Tax, order.TotalAmount,
            order.Notes, order.Items, order.CreatedAt, order.UpdatedAt);
    }

    public async Task<Result<IReadOnlyList<OrderItemResponse>>> GetItemsAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await dbContext.Orders.AnyAsync(o => o.Id == id, cancellationToken))
        {
            return OrderErrors.NotFound;
        }

        var items = await dbContext.OrderItems.AsNoTracking()
            .Where(i => i.OrderId == id)
            .OrderBy(i => i.Product!.Name)
            .Select(ToItem)
            .ToListAsync(cancellationToken);

        return items;
    }

    /// <summary>
    /// Creates an order in one transaction:
    /// <list type="number">
    ///   <item>validate the customer and products (they must exist and be active),</item>
    ///   <item>reserve stock per product with <c>UPDATE ... SET StockQuantity = StockQuantity - @q
    ///   WHERE Id = @id AND IsActive = 1 AND StockQuantity &gt;= @q</c>, in a fixed product order to avoid deadlocks,</item>
    ///   <item>price every line from the current product price (snapshot), compute tax and totals,</item>
    ///   <item>insert the order and its items, then commit.</item>
    /// </list>
    /// Any failure rolls back every stock change. Concurrent orders can never oversell: the
    /// conditional UPDATE is evaluated under a row lock at write time.
    /// </summary>
    public async Task<Result<OrderDetailsResponse>> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var customerId = request.CustomerId!.Value;

        // Duplicate lines for one product are merged, so stock is checked against the full quantity.
        var lines = request.Items
            .GroupBy(i => i.ProductId!.Value)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity!.Value)))
            .OrderBy(l => l.ProductId)
            .ToList();

        if (!await dbContext.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, cancellationToken))
        {
            return OrderErrors.CustomerInvalid;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var created = await CreateInTransactionAsync(customerId, request.Notes, lines, cancellationToken);
                if (!created.IsSuccess)
                {
                    return created.Error;
                }

                LogOrderCreated(created.Value, lines.Count);
                return await GetAsync(created.Value, cancellationToken);
            }
            catch (DbUpdateException ex) when (attempt < MaxOrderNumberAttempts && ex.IsUniqueViolation("OrderNumber"))
            {
                // Practically impossible 40-bit collision: the transaction was rolled back; try a new number.
                LogOrderNumberCollision(attempt);
            }
        }
    }

    private Task<Result<Guid>> CreateInTransactionAsync(
        Guid customerId,
        string? notes,
        IReadOnlyList<(Guid ProductId, int Quantity)> lines,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        // The whole block is re-run from scratch if SQL Server reports a transient failure.
        return strategy.ExecuteAsync(async ct =>
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await dbContext.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

            var invalid = productIds.Where(id => !products.TryGetValue(id, out var p) || !p.IsActive).ToList();
            if (invalid.Count > 0)
            {
                return (Result<Guid>)OrderErrors.ProductsInvalid(invalid);
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;

            foreach (var (productId, quantity) in lines)
            {
                var reserved = await dbContext.Products
                    .Where(p => p.Id == productId && p.IsActive && p.StockQuantity >= quantity)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(p => p.StockQuantity, p => p.StockQuantity - quantity)
                            .SetProperty(p => p.UpdatedAt, now),
                        ct);

                if (reserved == 0)
                {
                    // Rolled back when the transaction is disposed without commit.
                    var available = await dbContext.Products.AsNoTracking()
                        .Where(p => p.Id == productId)
                        .Select(p => p.StockQuantity)
                        .SingleAsync(ct);

                    return OrderErrors.InsufficientStock(products[productId].Sku, quantity, available);
                }
            }

            // Prices come from the database, never from the request: UnitPrice is a snapshot of Product.Price.
            var order = new Order(OrderNumberGenerator.Next(now), customerId, now, notes);
            foreach (var (productId, quantity) in lines)
            {
                order.AddItem(products[productId], quantity);
            }

            order.ApplyTaxRate(orderSettings.Value.TaxRate);

            // decimal(18,2) holds at most 9,999,999,999,999,999.99; SQL Server would fail the insert
            // with an arithmetic overflow (a 500). Returning here also rolls back the stock reservation.
            if (order.TotalAmount > MoneyAttribute.MaxValue)
            {
                return OrderErrors.TotalOutOfRange;
            }

            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return (Result<Guid>)order.Id;
        }, cancellationToken);
    }

    /// <summary>
    /// Applies a permitted transition. The status update is guarded by an optimistic-concurrency
    /// check (<c>WHERE Id = @id AND Status = @current</c>), so of two concurrent requests only one
    /// succeeds. A cancellation restores stock in the same transaction, which makes the restoration
    /// happen exactly once.
    /// </summary>
    public async Task<Result<OrderDetailsResponse>> ChangeStatusAsync(
        Guid id,
        OrderStatus newStatus,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        Result<OrderStatus> outcome;
        try
        {
            outcome = await strategy.ExecuteAsync(async ct =>
            {
                dbContext.ChangeTracker.Clear();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

                var order = await dbContext.Orders
                    .Include(o => o.Items)
                    .SingleOrDefaultAsync(o => o.Id == id, ct);

                if (order is null)
                {
                    return (Result<OrderStatus>)OrderErrors.NotFound;
                }

                var previous = order.Status;
                if (!order.CanTransitionTo(newStatus))
                {
                    return OrderErrors.InvalidTransition(previous, newStatus, order.AllowedTransitions);
                }

                order.ChangeStatus(newStatus);
                await dbContext.SaveChangesAsync(ct);

                if (newStatus == OrderStatus.Cancelled)
                {
                    var now = timeProvider.GetUtcNow().UtcDateTime;
                    foreach (var line in order.Items.GroupBy(i => i.ProductId).OrderBy(g => g.Key))
                    {
                        var quantity = line.Sum(i => i.Quantity);
                        await dbContext.Products
                            .Where(p => p.Id == line.Key)
                            .ExecuteUpdateAsync(
                                setters => setters
                                    .SetProperty(p => p.StockQuantity, p => p.StockQuantity + quantity)
                                    .SetProperty(p => p.UpdatedAt, now),
                                ct);
                    }
                }

                await transaction.CommitAsync(ct);
                return (Result<OrderStatus>)previous;
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OrderErrors.ConcurrentStatusChange;
        }

        if (!outcome.IsSuccess)
        {
            return outcome.Error;
        }

        LogStatusChanged(id, outcome.Value, newStatus);
        return await GetAsync(id, cancellationToken);
    }

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "Order {OrderId} created with {LineCount} lines.")]
    private partial void LogOrderCreated(Guid orderId, int lineCount);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Warning, Message = "Order number collision on attempt {Attempt}; retrying.")]
    private partial void LogOrderNumberCollision(int attempt);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Information, Message = "Order {OrderId} changed from {From} to {To}.")]
    private partial void LogStatusChanged(Guid orderId, OrderStatus from, OrderStatus to);
}
