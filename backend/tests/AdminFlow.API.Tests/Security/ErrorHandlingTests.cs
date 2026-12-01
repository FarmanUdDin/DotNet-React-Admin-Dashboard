using System.Net;
using System.Text;
using System.Text.Json;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;

namespace AdminFlow.API.Tests.Security;

/// <summary>
/// Errors in the <b>Production</b> environment: clients get consistent ProblemDetails with a trace id
/// and never exception messages, types, stack traces or configuration values.
/// </summary>
public sealed class ProductionErrorHandlingTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    [Fact]
    public async Task Unhandled_exceptions_return_a_generic_500_without_internal_details()
    {
        var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/test/failures/unhandled");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertNoInternals(body);

        using var problem = JsonDocument.Parse(body);
        Assert.Equal("An unexpected error occurred.", problem.RootElement.GetProperty("title").GetString());
        Assert.Equal(500, problem.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
        Assert.False(problem.RootElement.TryGetProperty("exception", out _));
    }

    [Fact]
    public async Task Domain_rule_violations_become_409_with_a_stable_code()
    {
        var response = await factory.CreateApiClient().GetAsync("/api/test/failures/domain");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("domain.rule_violation", await response.GetProblemCodeAsync());
        AssertNoInternals(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Malformed_json_returns_400_without_parser_internals()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var response = await admin.Client.PostAsync("/api/v1/categories",
            new StringContent("{\"name\": \"Unclosed", Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertNoInternals(body);
    }

    [Fact]
    public async Task Swagger_is_not_exposed_outside_development()
    {
        var anonymous = factory.CreateApiClient();
        var admin = await BusinessApi.SignInAdminAsync(factory);

        // Anonymous callers hit the fallback policy (401) and learn nothing; even an admin gets 404.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/swagger/v1/swagger.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/swagger/v1/swagger.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/swagger/index.html")).StatusCode);
    }

    [Fact]
    public async Task Unknown_routes_do_not_reveal_whether_they_exist_to_anonymous_callers()
    {
        var anonymous = await factory.CreateApiClient().GetAsync("/api/v1/does-not-exist");
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var signedIn = await admin.GetAsync("/api/v1/does-not-exist");

        // Unknown and protected routes look identical (401) until the caller is signed in.
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, signedIn.StatusCode);
        AssertNoInternals(await anonymous.Content.ReadAsStringAsync());
        AssertNoInternals(await signedIn.Content.ReadAsStringAsync());
    }

    private static void AssertNoInternals(string body)
    {
        Assert.DoesNotContain(FailureProbeController.SensitiveDetail, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Pr0be-Secret-Value", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("JsonException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminFlow.API.Tests", body, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", body, StringComparison.OrdinalIgnoreCase);
    }
}
