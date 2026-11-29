using AdminFlow.API.Authorization;
using AdminFlow.API.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>
/// Orders. All roles can view, create and progress orders (the Staff workflow); cancelling
/// requires Admin or Manager because it restores stock and removes revenue.
/// </summary>
[ApiController]
[Route("api/v1/orders")]
[Authorize(Policy = AuthorizationPolicies.CanProcessOrders)]
public sealed class OrdersController(IOrderService orders, IAuthorizationService authorization) : ControllerBase
{
    /// <summary>
    /// Lists orders, newest first by default. Search: order number, customer name or email.
    /// Filters: status, customerId, from/to (UTC dates, inclusive). Sort: orderDate, orderNumber, totalAmount, status.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<OrderSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] OrderListQuery query, CancellationToken cancellationToken) =>
        Ok(await orders.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<OrderDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await orders.GetAsync(id, cancellationToken));

    [HttpGet("{id:guid}/items")]
    [ProducesResponseType<IReadOnlyList<OrderItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Items(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await orders.GetItemsAsync(id, cancellationToken));

    /// <summary>
    /// Creates an order from product ids and quantities. Prices, tax and totals are calculated by
    /// the server; stock is reserved atomically, or the whole order is rejected.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<OrderDetailsResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateOrderRequest request, CancellationToken cancellationToken) =>
        this.CreatedOrProblem(await orders.CreateAsync(request, cancellationToken), nameof(Get), o => o.Id);

    /// <summary>
    /// Changes the status along the allowed transitions (see <c>allowedTransitions</c> in the order).
    /// Cancelling restores stock and requires Admin or Manager.
    /// </summary>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<OrderDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(Guid id, UpdateOrderStatusRequest request, CancellationToken cancellationToken)
    {
        var status = request.Status!.Value;

        if (status == OrderStatus.Cancelled
            && !(await authorization.AuthorizeAsync(User, AuthorizationPolicies.CanManageOrders)).Succeeded)
        {
            return Forbid();
        }

        return this.OkOrProblem(await orders.ChangeStatusAsync(id, status, cancellationToken));
    }
}
