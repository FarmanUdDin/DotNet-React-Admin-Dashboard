using System.Security.Claims;
using AdminFlow.Application.Common.Results;
using AdminFlow.Infrastructure.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Common;

internal static class ControllerExtensions
{
    /// <summary>200 with the value, or the mapped ProblemDetails.</summary>
    public static IActionResult OkOrProblem<T>(this ControllerBase controller, Result<T> result) =>
        result.IsSuccess ? controller.Ok(result.Value) : controller.ToProblem(result.Error);

    /// <summary>201 with a Location header pointing at <paramref name="getActionName"/>, or the mapped ProblemDetails.</summary>
    public static IActionResult CreatedOrProblem<T>(
        this ControllerBase controller,
        Result<T> result,
        string getActionName,
        Func<T, Guid> id) =>
        result.IsSuccess
            ? controller.CreatedAtAction(getActionName, new { id = id(result.Value) }, result.Value)
            : controller.ToProblem(result.Error);

    /// <summary>The authenticated user's id from the validated access token (<c>sub</c>), never from the request.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(AdminFlowClaimTypes.Subject), out var id)
            ? id
            : throw new InvalidOperationException("The authenticated principal has no valid subject.");
}
