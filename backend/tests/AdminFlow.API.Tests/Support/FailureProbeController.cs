using AdminFlow.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Tests.Support;

/// <summary>
/// Test-only endpoints that fail on purpose, so the global exception handling can be checked
/// through the real pipeline. Registered only by the test factories; never part of the API.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/test/failures")]
public sealed class FailureProbeController : ControllerBase
{
    /// <summary>Text that must never reach a client: it imitates a connection string with a secret.</summary>
    public const string SensitiveDetail = "Server=internal-sql-01;Password=Pr0be-Secret-Value";

    [HttpGet("unhandled")]
    public IActionResult Unhandled() => throw new InvalidOperationException(SensitiveDetail);

    [HttpGet("domain")]
    public IActionResult Domain() => throw new DomainException("Probe rule violated.");

    /// <summary>
    /// Waits until the client disconnects, then fails the way a database provider does when its
    /// command is cancelled (SqlException "Operation cancelled by user" is not an OperationCanceledException).
    /// </summary>
    [HttpGet("client-abort")]
    public async Task<IActionResult> ClientAbort()
    {
        try
        {
            await Task.Delay(Timeout.Infinite, HttpContext.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            // Expected: the client went away.
        }

        throw new InvalidOperationException("A severe error occurred on the current command. Operation cancelled by user.");
    }
}
