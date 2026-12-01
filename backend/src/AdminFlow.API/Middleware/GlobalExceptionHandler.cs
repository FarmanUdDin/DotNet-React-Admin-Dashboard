using AdminFlow.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Middleware;

/// <summary>
/// Converts unhandled exceptions into RFC 9457 ProblemDetails responses without leaking
/// internal details. A domain-rule violation or a concurrency conflict that slips past the
/// application checks becomes a 409; everything else is a generic 500.
/// </summary>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>Non-standard "client closed request" status (nginx convention), as ASP.NET Core uses.</summary>
    internal const int ClientClosedRequest = 499;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // The client disconnected (navigation, closed tab, cancelled fetch). Database providers report
        // this as their own exception type (SqlException "Operation cancelled by user"), which the
        // framework's OperationCanceledException check does not recognise. Nobody is waiting for a
        // response, so this is not a server error and must not be logged as one.
        if (httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request {Method} {Path} was cancelled by the client.",
                httpContext.Request.Method, httpContext.Request.Path);
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var problem = exception switch
        {
            // Domain messages describe the violated business rule and contain no internals.
            DomainException domain => Conflict("domain.rule_violation", domain.Message),
            DbUpdateConcurrencyException => Conflict(
                "concurrency_conflict", "The record was changed by another request. Reload it and try again."),
            _ => null
        };

        if (problem is null)
        {
            logger.LogError(exception, "Unhandled exception while processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);

            problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1"
            };
        }
        else
        {
            logger.LogWarning("Request {Method} {Path} rejected: {Code}",
                httpContext.Request.Method, httpContext.Request.Path, problem.Extensions["code"]);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }

    private static ProblemDetails Conflict(string code, string title) => new()
    {
        Status = StatusCodes.Status409Conflict,
        Title = title,
        Type = "https://tools.ietf.org/html/rfc9110#section-15.5.10",
        Extensions = { ["code"] = code }
    };
}
