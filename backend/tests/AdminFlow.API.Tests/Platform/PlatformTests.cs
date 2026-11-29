using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;

namespace AdminFlow.API.Tests.Platform;

public sealed class PlatformTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private readonly HttpClient _client = factory.CreateApiClient();

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    [InlineData("/api/v1/health")]
    public async Task Health_endpoints_are_anonymous(string url)
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Cors_preflight_allows_credentials_only_for_the_trusted_origin()
    {
        var trusted = await PreflightAsync(AdminFlowApiFactory.FrontendOrigin);
        Assert.Equal(AdminFlowApiFactory.FrontendOrigin, trusted.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", trusted.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.Contains("x-requested-with", string.Join(",", trusted.Headers.GetValues("Access-Control-Allow-Headers")),
            StringComparison.OrdinalIgnoreCase);

        var untrusted = await PreflightAsync("https://evil.example");
        Assert.False(untrusted.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(untrusted.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private Task<HttpResponseMessage> PreflightAsync(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/refresh");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "x-requested-with,content-type");
        return _client.SendAsync(request);
    }
}

public sealed class StrictRateLimitFactory : AdminFlowApiFactory
{
    protected override IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["RateLimiting:Login:PermitLimit"] = "3",
        ["RateLimiting:Login:WindowSeconds"] = "600",
        ["RateLimiting:Refresh:PermitLimit"] = "2",
        ["RateLimiting:Refresh:WindowSeconds"] = "600",
        ["RateLimiting:Register:PermitLimit"] = "1",
        ["RateLimiting:Register:WindowSeconds"] = "600"
    };
}

public sealed class RateLimitingTests(StrictRateLimitFactory factory) : IClassFixture<StrictRateLimitFactory>
{
    [Fact]
    public async Task Login_refresh_and_registration_return_429_with_retry_after_when_exceeded()
    {
        var client = factory.CreateApiClient();

        // Login: limit 3.
        for (var i = 0; i < 3; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.LoginAsync("x@adminflow.test", "Wrong-Pa55word!")).StatusCode);
        }

        var limited = await client.LoginAsync("x@adminflow.test", "Wrong-Pa55word!");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Equal("rate_limit.exceeded", await limited.GetProblemCodeAsync());
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);

        // Refresh: limit 2, independent from login.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(null)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.RefreshAsync(null)).StatusCode);

        // Registration: limit 1.
        var body = new
        {
            firstName = "A", lastName = "B", email = "",
            password = AdminFlowApiFactory.DefaultPassword, confirmPassword = AdminFlowApiFactory.DefaultPassword
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/register", body)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/v1/auth/register", body)).StatusCode);

        // Endpoints without a policy are not limited.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}
