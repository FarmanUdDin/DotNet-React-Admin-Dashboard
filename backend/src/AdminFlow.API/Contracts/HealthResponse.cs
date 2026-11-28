namespace AdminFlow.API.Contracts;

/// <summary>
/// Response body returned by <c>GET /api/v1/health</c>.
/// </summary>
public sealed record HealthResponse(
    string Status,
    string Application,
    string Version,
    DateTimeOffset Timestamp);
