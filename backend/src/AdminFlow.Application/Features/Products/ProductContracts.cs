using System.ComponentModel.DataAnnotations;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Common.Validation;

namespace AdminFlow.Application.Features.Products;

/// <summary><c>GET /api/v1/products</c>: search by name or SKU, filter by category and <c>isActive</c>.</summary>
public sealed record ProductListQuery : PagedQuery
{
    [AllowedSortFields("name", "sku", "price", "stock", "createdAt")]
    public string? SortBy { get; init; }

    public Guid? CategoryId { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record ProductResponse(
    Guid Id,
    string Name,
    string Sku,
    string? Description,
    decimal Price,
    int StockQuantity,
    bool IsActive,
    Guid CategoryId,
    string CategoryName,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Fields shared by create and update. Stock is never set by an update.</summary>
public abstract record ProductDetailsRequest
{
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [StringLength(64, MinimumLength = 1)]
    [RegularExpression(@"^\s*[A-Za-z0-9][A-Za-z0-9._\-]*\s*$",
        ErrorMessage = "The SKU may contain letters, digits, '.', '_' and '-'.")]
    public string Sku { get; init; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; init; }

    [Required]
    [Money]
    public decimal? Price { get; init; }

    [Required]
    public Guid? CategoryId { get; init; }
}

public sealed record CreateProductRequest : ProductDetailsRequest
{
    /// <summary>Opening stock. Later changes go through the stock-adjustment endpoint.</summary>
    [Range(0, 1_000_000)]
    public int InitialStock { get; init; }
}

public sealed record UpdateProductRequest : ProductDetailsRequest;

/// <summary>
/// A relative stock change: positive to receive goods, negative to remove them
/// (damage, correction). The resulting stock can never be negative.
/// </summary>
public sealed record AdjustStockRequest
{
    [Required]
    [Range(-1_000_000, 1_000_000)]
    public int? QuantityChange { get; init; }
}

public sealed record StockAdjustmentResponse(Guid ProductId, string Sku, int QuantityChange, int StockQuantity);

public interface IProductService
{
    Task<PagedResult<ProductResponse>> ListAsync(ProductListQuery query, CancellationToken cancellationToken);

    Task<Result<ProductResponse>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<ProductResponse>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken);

    Task<Result<ProductResponse>> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken);

    Task<Result<ProductResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken);

    Task<Result<StockAdjustmentResponse>> AdjustStockAsync(Guid id, AdjustStockRequest request, CancellationToken cancellationToken);
}

public static class ProductErrors
{
    public static readonly Error NotFound = CommonErrors.NotFound("Product");

    public static readonly Error DuplicateSku = new(
        "product.duplicate_sku", "A product with this SKU already exists.", ErrorType.Conflict);

    public static readonly Error CategoryInvalid = CommonErrors.Validation(
        "CategoryId", "The category does not exist or is inactive.");

    public static readonly Error ZeroAdjustment = CommonErrors.Validation(
        "QuantityChange", "The quantity change must not be zero.");

    public static Error InsufficientStock(int available) => new(
        "product.insufficient_stock",
        $"The adjustment would make stock negative; only {available} units are in stock.",
        ErrorType.Conflict);
}
