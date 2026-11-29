using AdminFlow.API.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace AdminFlow.API.Authentication;

/// <summary>
/// CSRF protection for endpoints authenticated by the refresh-token cookie (refresh and
/// logout). This is defense in depth on top of the <c>SameSite=Strict</c> cookie:
/// <list type="number">
///   <item>The request must carry <c>X-Requested-With: XMLHttpRequest</c>. HTML forms cannot set
///   custom headers, and cross-origin scripts cannot either without a CORS preflight, which only
///   trusted origins pass.</item>
///   <item>If an <c>Origin</c> header is present, it must be the API's own origin or one of
///   <c>Cors:AllowedOrigins</c>.</item>
/// </list>
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireCsrfHeaderAttribute : Attribute, IAuthorizationFilter
{
    public const string HeaderName = "X-Requested-With";
    public const string HeaderValue = "XMLHttpRequest";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;

        if (!string.Equals(request.Headers[HeaderName], HeaderValue, StringComparison.Ordinal))
        {
            Reject(context, "csrf.missing_header", $"The '{HeaderName}: {HeaderValue}' header is required.");
            return;
        }

        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
        {
            return;
        }

        var ownOrigin = $"{request.Scheme}://{request.Host}";
        var allowedOrigins = context.HttpContext.RequestServices
            .GetRequiredService<IOptions<CorsSettings>>().Value.AllowedOrigins;

        var trusted = string.Equals(origin, ownOrigin, StringComparison.OrdinalIgnoreCase)
            || allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);

        if (!trusted)
        {
            Reject(context, "csrf.untrusted_origin", "The request origin is not allowed.");
        }
    }

    private static void Reject(AuthorizationFilterContext context, string code, string detail)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateProblemDetails(
            context.HttpContext,
            StatusCodes.Status403Forbidden,
            title: "Cross-site request rejected.",
            detail: detail);
        problem.Extensions["code"] = code;

        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
