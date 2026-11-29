using System.ComponentModel.DataAnnotations;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;

namespace AdminFlow.Application.Features.Categories;

/// <summary><c>GET /api/v1/categories</c>: search by name, filter by <c>isActive</c>.</summary>
public sealed record CategoryListQuery : PagedQuery
{
    [AllowedSortFields("name", "createdAt", "productCount")]
    public string? SortBy { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    int ProductCount,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Body for creating or updating a category.</summary>
public sealed record SaveCategoryRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; init; }
}

public interface ICategoryService
{
    Task<PagedResult<CategoryResponse>> ListAsync(CategoryListQuery query, CancellationToken cancellationToken);

    Task<Result<CategoryResponse>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<CategoryResponse>> CreateAsync(SaveCategoryRequest request, CancellationToken cancellationToken);

    Task<Result<CategoryResponse>> UpdateAsync(Guid id, SaveCategoryRequest request, CancellationToken cancellationToken);

    Task<Result<CategoryResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken);
}

public static class CategoryErrors
{
    public static readonly Error NotFound = CommonErrors.NotFound("Category");

    public static readonly Error DuplicateName = new(
        "category.duplicate_name", "A category with this name already exists.", ErrorType.Conflict);
}
