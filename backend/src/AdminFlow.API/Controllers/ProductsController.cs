using AdminFlow.API.Authorization;
using AdminFlow.API.Common;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>Products. Read: all roles. Write and stock: Admin and Manager. Products are deactivated, never deleted.</summary>
[ApiController]
[Route("api/v1/products")]
[Authorize(Policy = AuthorizationPolicies.CanViewProducts)]
public sealed class ProductsController(IProductService products) : ControllerBase
{
    /// <summary>
    /// Lists products. Search: name or SKU. Filters: categoryId, isActive.
    /// Sort: name (default), sku, price, stock, createdAt.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] ProductListQuery query, CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await products.GetAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateProductRequest request, CancellationToken cancellationToken) =>
        this.CreatedOrProblem(await products.CreateAsync(request, cancellationToken), nameof(Get), p => p.Id);

    /// <summary>Updates details and the current price. Stock cannot be changed here; past orders keep their prices.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, UpdateProductRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await products.UpdateAsync(id, request, cancellationToken));

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetStatus(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await products.SetStatusAsync(id, request, cancellationToken));

    /// <summary>
    /// Adjusts stock by a relative amount (e.g. +50 received, -2 damaged). The change is applied
    /// atomically; it is rejected with 409 if stock would become negative.
    /// </summary>
    [HttpPatch("{id:guid}/stock")]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    [ProducesResponseType<StockAdjustmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AdjustStock(Guid id, AdjustStockRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await products.AdjustStockAsync(id, request, cancellationToken));
}
