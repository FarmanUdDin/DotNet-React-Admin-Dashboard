using AdminFlow.API.Middleware;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;

namespace AdminFlow.API.Extensions;

/// <summary>
/// API-layer service registrations, kept out of Program.cs for readability.
/// </summary>
internal static class ServiceCollectionExtensions
{
    public const string FrontendCorsPolicy = "FrontendPolicy";

    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddControllers();

        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context =>
                context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "AdminFlow API",
                Version = "v1",
                Description = "ASP.NET Core Web API for the AdminFlow admin dashboard."
            }));

        var allowedOrigins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        services.AddCors(options =>
            options.AddPolicy(FrontendCorsPolicy, policy =>
                policy.WithOrigins(allowedOrigins)
                      .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                      .WithHeaders("Content-Type", "Authorization", "Accept", "X-Requested-With")));

        services.AddHealthChecks();

        return services;
    }
}
