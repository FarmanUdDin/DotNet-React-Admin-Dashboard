using AdminFlow.API.Authorization;
using AdminFlow.Application.Features.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>
/// Dashboard analytics (all roles). Revenue counts orders that are Confirmed, Processing,
/// Shipped or Delivered; Pending and Cancelled orders are excluded. All dates are UTC.
/// </summary>
[ApiController]
[Route("api/v1/dashboard")]
[Authorize(Policy = AuthorizationPolicies.CanViewDashboard)]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType<DashboardSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken) =>
        Ok(await dashboard.GetSummaryAsync(cancellationToken));

    /// <summary>Revenue and order count per day, week (Monday start) or month for an inclusive UTC date range (max 731 days).</summary>
    [HttpGet("sales-overview")]
    [ProducesResponseType<SalesOverviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SalesOverview([FromQuery] SalesOverviewQuery query, CancellationToken cancellationToken) =>
        Ok(await dashboard.GetSalesOverviewAsync(query, cancellationToken));

    /// <summary>The most recent orders (any status). <c>limit</c>: 1–50, default 5.</summary>
    [HttpGet("recent-orders")]
    [ProducesResponseType<IReadOnlyList<RecentOrderResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RecentOrders([FromQuery] RecentOrdersQuery query, CancellationToken cancellationToken) =>
        Ok(await dashboard.GetRecentOrdersAsync(query, cancellationToken));

    /// <summary>Best-selling products from revenue orders. <c>rankBy</c>: revenue (default) or quantity; optional from/to.</summary>
    [HttpGet("top-products")]
    [ProducesResponseType<IReadOnlyList<TopProductResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> TopProducts([FromQuery] TopProductsQuery query, CancellationToken cancellationToken) =>
        Ok(await dashboard.GetTopProductsAsync(query, cancellationToken));
}
