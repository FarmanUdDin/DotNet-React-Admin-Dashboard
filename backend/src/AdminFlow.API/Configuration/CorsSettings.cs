namespace AdminFlow.API.Configuration;

/// <summary>Trusted frontend origins, bound from the <c>Cors</c> section.</summary>
public sealed class CorsSettings
{
    public const string SectionName = "Cors";

    public const string FrontendPolicy = "FrontendPolicy";

    /// <summary>Exact origins (scheme, host and port). Wildcards are not supported.</summary>
    public string[] AllowedOrigins { get; set; } = [];
}
