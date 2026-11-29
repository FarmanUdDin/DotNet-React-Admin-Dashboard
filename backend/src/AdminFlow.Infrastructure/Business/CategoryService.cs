using System.Linq.Expressions;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Querying;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Business;

internal sealed class CategoryService(ApplicationDbContext dbContext) : ICategoryService
{
    private static readonly Dictionary<string, Expression<Func<Category, object?>>> SortKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = c => c.Name,
            ["createdAt"] = c => c.CreatedAt,
            ["productCount"] = c => c.Products.Count()
        };

    private static readonly Expression<Func<Category, CategoryResponse>> ToResponse = c => new CategoryResponse(
        c.Id, c.Name, c.Description, c.IsActive, c.Products.Count(), c.CreatedAt, c.UpdatedAt);

    public Task<PagedResult<CategoryResponse>> ListAsync(CategoryListQuery query, CancellationToken cancellationToken)
    {
        var categories = dbContext.Categories.AsNoTracking();

        if (query.SearchTerm is { } term)
        {
            var pattern = QueryExtensions.ContainsPattern(term);
            categories = categories.Where(c => EF.Functions.Like(c.Name, pattern, QueryExtensions.LikeEscape));
        }

        if (query.IsActive is { } isActive)
        {
            categories = categories.Where(c => c.IsActive == isActive);
        }

        return categories
            .OrderByKey(query.SortBy, query.IsDescending, SortKeys, "name", c => c.Id)
            .Select(ToResponse)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<Result<CategoryResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await dbContext.Categories.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(ToResponse)
            .SingleOrDefaultAsync(cancellationToken);

        return category is null ? CategoryErrors.NotFound : category;
    }

    public async Task<Result<CategoryResponse>> CreateAsync(SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await NameExistsAsync(name, excludeId: null, cancellationToken))
        {
            return CategoryErrors.DuplicateName;
        }

        var category = new Category(name, request.Description);
        dbContext.Categories.Add(category);

        return await SaveAsync(category.Id, cancellationToken);
    }

    public async Task<Result<CategoryResponse>> UpdateAsync(Guid id, SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await dbContext.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        var name = request.Name.Trim();
        if (await NameExistsAsync(name, excludeId: id, cancellationToken))
        {
            return CategoryErrors.DuplicateName;
        }

        category.UpdateDetails(name, request.Description);
        return await SaveAsync(id, cancellationToken);
    }

    /// <summary>
    /// Categories are never deleted: products and historical orders refer to them.
    /// Deactivating a category hides it from new products; existing products are unaffected.
    /// </summary>
    public async Task<Result<CategoryResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken)
    {
        var category = await dbContext.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        if (request.IsActive == true)
        {
            category.Activate();
        }
        else
        {
            category.Deactivate();
        }

        return await SaveAsync(id, cancellationToken);
    }

    private Task<bool> NameExistsAsync(string name, Guid? excludeId, CancellationToken cancellationToken) =>
        dbContext.Categories.AnyAsync(c => c.Name == name && c.Id != excludeId, cancellationToken);

    private async Task<Result<CategoryResponse>> SaveAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation("Name"))
        {
            // A concurrent request created the same name after our check.
            return CategoryErrors.DuplicateName;
        }

        return await GetAsync(id, cancellationToken);
    }
}
