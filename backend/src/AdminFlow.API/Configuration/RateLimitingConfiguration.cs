using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace AdminFlow.API.Configuration;

/// <summary>Names of the rate-limiting policies applied to sensitive endpoints.</summary>
public static class RateLimitPolicies
{
    public const string Login = "auth-login";
    public const string Register = "auth-register";
    public const string Refresh = "auth-refresh";
}

/// <summary>A fixed window of <see cref="PermitLimit"/> requests per client IP address.</summary>
public sealed class FixedWindowSettings
{
    [Range(1, 10_000)]
    public int PermitLimit { get; set; }

    [Range(1, 86_400)]
    public int WindowSeconds { get; set; }
}

/// <summary>
/// Per-IP limits, bound from the <c>RateLimiting</c> section. They slow down automated
/// abuse; per-account brute force is handled by the Identity lockout.
/// </summary>
public sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    /// <summary>Generous enough for many users behind one shared NAT address.</summary>
    public FixedWindowSettings Login { get; set; } = new() { PermitLimit = 20, WindowSeconds = 60 };

    public FixedWindowSettings Register { get; set; } = new() { PermitLimit = 5, WindowSeconds = 900 };

    public FixedWindowSettings Refresh { get; set; } = new() { PermitLimit = 30, WindowSeconds = 60 };
}

internal static class RateLimitingConfiguration
{
    public static IServiceCollection AddAdminFlowRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingSettings>()
            .Bind(configuration.GetSection(RateLimitingSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            AddPerIpPolicy(options, RateLimitPolicies.Login, s => s.Login);
            AddPerIpPolicy(options, RateLimitPolicies.Register, s => s.Register);
            AddPerIpPolicy(options, RateLimitPolicies.Refresh, s => s.Refresh);
        });

        return services;
    }

    private static void AddPerIpPolicy(
        RateLimiterOptions options,
        string policyName,
        Func<RateLimitingSettings, FixedWindowSettings> select) =>
        options.AddPolicy(policyName, httpContext =>
        {
            var settings = select(httpContext.RequestServices.GetRequiredService<IOptions<RateLimitingSettings>>().Value);

            // Behind a reverse proxy, configure ForwardedHeaders so this is the real client address.
            var clientKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(clientKey, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.PermitLimit,
                Window = TimeSpan.FromSeconds(settings.WindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        });

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            httpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests. Please wait before trying again.",
                Type = "https://tools.ietf.org/html/rfc6585#section-4",
                Extensions = { ["code"] = "rate_limit.exceeded" }
            }
        });
    }
}
