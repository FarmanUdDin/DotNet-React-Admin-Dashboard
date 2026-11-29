using System.Text.Json.Serialization;
using AdminFlow.API.Authentication;
using AdminFlow.API.Authorization;
using AdminFlow.API.Configuration;
using AdminFlow.API.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi;

namespace AdminFlow.API.Extensions;

/// <summary>
/// API-layer service registrations, kept out of Program.cs for readability.
/// </summary>
internal static class ServiceCollectionExtensions
{
    public const string FrontendCorsPolicy = CorsSettings.FrontendPolicy;

    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Enums travel as names ("Pending", "Cancelled"); numeric values are rejected.
        services.AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(
                new JsonStringEnumConverter(allowIntegerValues: false)));

        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context =>
                context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddAdminFlowSwagger();
        services.AddAdminFlowCors(configuration);
        services.AddAdminFlowAuthentication(configuration);
        services.AddAdminFlowAuthorization();
        services.AddAdminFlowRateLimiting(configuration);

        services.AddHealthChecks();

        return services;
    }

    private static void AddAdminFlowAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // Token validation parameters come from the validated JwtOptions (Infrastructure).
        services.ConfigureOptions<ConfigureJwtBearerOptions>();

        services.AddOptions<RefreshTokenCookieOptions>()
            .Bind(configuration.GetSection(RefreshTokenCookieOptions.SectionName));
        services.AddSingleton<RefreshTokenCookie>();
    }

    private static void AddAdminFlowCors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CorsSettings>()
            .Bind(configuration.GetSection(CorsSettings.SectionName))
            .Validate(
                settings => settings.AllowedOrigins.All(o => Uri.TryCreate(o, UriKind.Absolute, out _) && !o.Contains('*')),
                "Cors:AllowedOrigins must contain absolute origins without wildcards.")
            .ValidateOnStart();

        var allowedOrigins = configuration.GetSection(CorsSettings.SectionName).Get<CorsSettings>()?.AllowedOrigins ?? [];

        // Credentials (the refresh-token cookie) are allowed only for these explicit origins,
        // never together with AllowAnyOrigin.
        services.AddCors(options =>
            options.AddPolicy(FrontendCorsPolicy, policy =>
                policy.WithOrigins(allowedOrigins)
                      .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                      .WithHeaders("Content-Type", "Authorization", "Accept", RequireCsrfHeaderAttribute.HeaderName)
                      .AllowCredentials()
                      .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));
    }

    private static void AddAdminFlowSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "AdminFlow API",
                Version = "v1",
                Description = "ASP.NET Core Web API for the AdminFlow admin dashboard."
            });

            const string schemeId = "Bearer";
            options.AddSecurityDefinition(schemeId, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Paste the accessToken returned by POST /api/v1/auth/login (without the 'Bearer ' prefix)."
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(schemeId, document)] = []
            });

            options.OperationFilter<CsrfHeaderOperationFilter>();

            var xmlFile = Path.Combine(AppContext.BaseDirectory, "AdminFlow.API.xml");
            if (File.Exists(xmlFile))
            {
                options.IncludeXmlComments(xmlFile);
            }
        });
    }
}
