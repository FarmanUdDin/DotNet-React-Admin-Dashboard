using AdminFlow.API.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Tests.Support;

/// <summary>
/// Test-only endpoints, one per authorization policy, so the real policies can be checked
/// through the full pipeline before the business endpoints exist (Milestone 4).
/// Registered only by <see cref="AdminFlowApiFactory"/>; never part of the API.
/// </summary>
[ApiController]
[Route("api/test/authorization")]
public sealed class AuthorizationProbeController : ControllerBase
{
    /// <summary>No [Authorize]: protected by the fallback policy.</summary>
    [HttpGet("fallback")]
    public IActionResult Fallback() => Ok();

    [HttpGet(AuthorizationPolicies.CanManageUsers)]
    [Authorize(Policy = AuthorizationPolicies.CanManageUsers)]
    public IActionResult ManageUsers() => Ok();

    [HttpGet(AuthorizationPolicies.CanManageProducts)]
    [Authorize(Policy = AuthorizationPolicies.CanManageProducts)]
    public IActionResult ManageProducts() => Ok();

    [HttpGet(AuthorizationPolicies.CanManageCustomers)]
    [Authorize(Policy = AuthorizationPolicies.CanManageCustomers)]
    public IActionResult ManageCustomers() => Ok();

    [HttpGet(AuthorizationPolicies.CanViewCustomers)]
    [Authorize(Policy = AuthorizationPolicies.CanViewCustomers)]
    public IActionResult ViewCustomers() => Ok();

    [HttpGet(AuthorizationPolicies.CanManageOrders)]
    [Authorize(Policy = AuthorizationPolicies.CanManageOrders)]
    public IActionResult ManageOrders() => Ok();

    [HttpGet(AuthorizationPolicies.CanProcessOrders)]
    [Authorize(Policy = AuthorizationPolicies.CanProcessOrders)]
    public IActionResult ProcessOrders() => Ok();

    [HttpGet(AuthorizationPolicies.CanViewDashboard)]
    [Authorize(Policy = AuthorizationPolicies.CanViewDashboard)]
    public IActionResult ViewDashboard() => Ok();

    [HttpGet(AuthorizationPolicies.CanViewReports)]
    [Authorize(Policy = AuthorizationPolicies.CanViewReports)]
    public IActionResult ViewReports() => Ok();
}
