using AdminFlow.API.Authorization;
using AdminFlow.API.Common;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>Customers. Read: all roles. Write: Admin and Manager.</summary>
[ApiController]
[Route("api/v1/customers")]
[Authorize(Policy = AuthorizationPolicies.CanViewCustomers)]
public sealed class CustomersController(ICustomerService customers, IOrderService orders) : ControllerBase
{
    /// <summary>
    /// Lists customers. Search: first name, last name, email, phone. Filter: isActive.
    /// Sort: lastName (default), firstName, email, createdAt.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CustomerResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] CustomerListQuery query, CancellationToken cancellationToken) =>
        Ok(await customers.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        this.OkOrProblem(await customers.GetAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.CanManageCustomers)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(SaveCustomerRequest request, CancellationToken cancellationToken) =>
        this.CreatedOrProblem(await customers.CreateAsync(request, cancellationToken), nameof(Get), c => c.Id);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageCustomers)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, SaveCustomerRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await customers.UpdateAsync(id, request, cancellationToken));

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.CanManageCustomers)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetStatus(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken) =>
        this.OkOrProblem(await customers.SetStatusAsync(id, request, cancellationToken));

    /// <summary>Deletes a customer without orders (e.g. a duplicate). Customers with orders return 409: deactivate them instead.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageCustomers)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await customers.DeleteAsync(id, cancellationToken);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error);
    }

    /// <summary>The customer's orders, newest first, with the same paging and filters as <c>GET /api/v1/orders</c>.</summary>
    [HttpGet("{id:guid}/orders")]
    [Authorize(Policy = AuthorizationPolicies.CanProcessOrders)]
    [ProducesResponseType<PagedResult<OrderSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Orders(Guid id, [FromQuery] OrderListQuery query, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(id, cancellationToken);
        if (!customer.IsSuccess)
        {
            return this.ToProblem(customer.Error);
        }

        return Ok(await orders.ListAsync(query with { CustomerId = id }, cancellationToken));
    }
}
