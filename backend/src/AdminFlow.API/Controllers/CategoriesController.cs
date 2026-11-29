using AdminFlow.API.Authorization;
using AdminFlow.API.Common;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Categories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>Product categories. Read: all roles. Write: Admin and Manager. Categories are deactivated, never deleted.</summary>
[ApiController]
[Route("api/v1/categories")]
[Authorize(Policy = AuthorizationPolicies.CanViewProducts)]
public sealed class CategoriesController(ICategoryService categories) : ControllerBase
{
    /// <summary>Lists categories. Search: name. Sort: name (default), createdAt, productCount.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CategoryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] CategoryListQuery query, CancellationToken cancellationToken) =>
        Ok(await categories.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await categories.GetAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(SaveCategoryRequest request, CancellationToken cancellationToken) =>
        this.CreatedOrProblem(await categories.CreateAsync(request, cancellationToken), nameof(Get), c => c.Id);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, SaveCategoryRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await categories.UpdateAsync(id, request, cancellationToken));

    /// <summary>Activates or deactivates a category. Existing products keep their category.</summary>
    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetStatus(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await categories.SetStatusAsync(id, request, cancellationToken));
}
