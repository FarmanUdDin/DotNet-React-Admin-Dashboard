using System.Linq.Expressions;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Products;
using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Querying;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Business;

internal sealed class ProductService(ApplicationDbContext dbContext, TimeProvider timeProvider) : IProductService
{
    private static readonly Dictionary<string, Expression<Func<Product, object?>>> SortKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = p => p.Name,
            ["sku"] = p => p.Sku,
            ["price"] = p => p.Price,
            ["stock"] = p => p.StockQuantity,
            ["createdAt"] = p => p.CreatedAt
        };

    private static readonly Expression<Func<Product, ProductResponse>> ToResponse = p => new ProductResponse(
        p.Id, p.Name, p.Sku, p.Description, p.Price, p.StockQuantity, p.IsActive,
        p.CategoryId, p.Category!.Name, p.CreatedAt, p.UpdatedAt);

    public Task<PagedResult<ProductResponse>> ListAsync(ProductListQuery query, CancellationToken cancellationToken)
    {
        var products = dbContext.Products.AsNoTracking();

        if (query.SearchTerm is { } term)
        {
            var pattern = QueryExtensions.ContainsPattern(term);
            products = products.Where(p =>
                EF.Functions.Like(p.Name, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(p.Sku, pattern, QueryExtensions.LikeEscape));
        }

        if (query.CategoryId is { } categoryId)
        {
            products = products.Where(p => p.CategoryId == categoryId);
        }

        if (query.IsActive is { } isActive)
        {
            products = products.Where(p => p.IsActive == isActive);
        }

        return products
            .OrderByKey(query.SortBy, query.IsDescending, SortKeys, "name", p => p.Id)
            .Select(ToResponse)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<Result<ProductResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var product = await dbContext.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ToResponse)
            .SingleOrDefaultAsync(cancellationToken);

        return product is null ? ProductErrors.NotFound : product;
    }

    public async Task<Result<ProductResponse>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        var categoryId = request.CategoryId!.Value;
        if (!await dbContext.Categories.AnyAsync(c => c.Id == categoryId && c.IsActive, cancellationToken))
        {
            return ProductErrors.CategoryInvalid;
        }

        var sku = NormalizeSku(request.Sku);
        if (await SkuExistsAsync(sku, excludeId: null, cancellationToken))
        {
            return ProductErrors.DuplicateSku;
        }

        var product = new Product(request.Name, sku, request.Price!.Value, request.InitialStock, categoryId, request.Description);
        dbContext.Products.Add(product);

        return await SaveAsync(product.Id, cancellationToken);
    }

    /// <summary>
    /// Updates descriptive fields and the current price. Stock is not part of the update, and
    /// existing order items keep the price they were bought at.
    /// </summary>
    public async Task<Result<ProductResponse>> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var product = await dbContext.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }

        var categoryId = request.CategoryId!.Value;
        if (categoryId != product.CategoryId
            && !await dbContext.Categories.AnyAsync(c => c.Id == categoryId && c.IsActive, cancellationToken))
        {
            return ProductErrors.CategoryInvalid;
        }

        var sku = NormalizeSku(request.Sku);
        if (await SkuExistsAsync(sku, excludeId: id, cancellationToken))
        {
            return ProductErrors.DuplicateSku;
        }

        product.UpdateDetails(request.Name, sku, request.Description);
        product.ChangePrice(request.Price!.Value);
        product.ChangeCategory(categoryId);

        return await SaveAsync(id, cancellationToken);
    }

    /// <summary>Products are deactivated, never deleted, because order history refers to them.</summary>
    public async Task<Result<ProductResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken)
    {
        var product = await dbContext.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }

        if (request.IsActive == true)
        {
            product.Activate();
        }
        else
        {
            product.Deactivate();
        }

        return await SaveAsync(id, cancellationToken);
    }

    /// <summary>
    /// Applies a relative change with one atomic statement:
    /// <c>UPDATE Products SET StockQuantity = StockQuantity + @change WHERE Id = @id AND StockQuantity + @change &gt;= 0</c>.
    /// Concurrent adjustments and order reservations can never lose updates or drive stock negative.
    /// </summary>
    public async Task<Result<StockAdjustmentResponse>> AdjustStockAsync(
        Guid id,
        AdjustStockRequest request,
        CancellationToken cancellationToken)
    {
        var change = request.QuantityChange!.Value;
        if (change == 0)
        {
            return ProductErrors.ZeroAdjustment;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var updated = await dbContext.Products
            .Where(p => p.Id == id && p.StockQuantity + change >= 0)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(p => p.StockQuantity, p => p.StockQuantity + change)
                    .SetProperty(p => p.UpdatedAt, now),
                cancellationToken);

        var current = await dbContext.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { p.Sku, p.StockQuantity })
            .SingleOrDefaultAsync(cancellationToken);

        if (current is null)
        {
            return ProductErrors.NotFound;
        }

        return updated == 1
            ? new StockAdjustmentResponse(id, current.Sku, change, current.StockQuantity)
            : ProductErrors.InsufficientStock(current.StockQuantity);
    }

    private static string NormalizeSku(string sku) => sku.Trim().ToUpperInvariant();

    private Task<bool> SkuExistsAsync(string sku, Guid? excludeId, CancellationToken cancellationToken) =>
        dbContext.Products.AnyAsync(p => p.Sku == sku && p.Id != excludeId, cancellationToken);

    private async Task<Result<ProductResponse>> SaveAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation("SKU"))
        {
            return ProductErrors.DuplicateSku;
        }

        return await GetAsync(id, cancellationToken);
    }
}
