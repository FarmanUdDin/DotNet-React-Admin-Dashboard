using AdminFlow.API.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

/// <summary>
/// Lightweight liveness endpoint describing the running API.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/health")]
[Produces("application/json")]
public sealed class HealthController(TimeProvider timeProvider) : ControllerBase
{
    private const string ApplicationName = "AdminFlow API";
    private const string ApplicationVersion = "1.0.0";

    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get() =>
        Ok(new HealthResponse(
            Status: "Healthy",
            Application: ApplicationName,
            Version: ApplicationVersion,
            Timestamp: timeProvider.GetUtcNow()));
}
