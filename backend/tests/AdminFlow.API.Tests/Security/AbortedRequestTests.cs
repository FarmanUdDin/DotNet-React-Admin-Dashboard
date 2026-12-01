using AdminFlow.API.Tests.Support;

namespace AdminFlow.API.Tests.Security;

/// <summary>
/// Requests the client abandons (navigation, closed tab, cancelled fetch) are not server errors:
/// they must not be logged at Error level, which would flood monitoring with false alarms.
/// </summary>
public sealed class AbortedRequestTests(LogCapturingApiFactory factory) : IClassFixture<LogCapturingApiFactory>
{
    [Fact]
    public async Task A_request_cancelled_by_the_client_is_logged_as_information_not_as_an_error()
    {
        var client = factory.CreateApiClient();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/test/failures/client-abort", cancel.Token));

        // The server side finishes asynchronously after the client is gone.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Entries().Any(e => e.Contains("was cancelled by the client", StringComparison.Ordinal)) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.Contains(Entries(), e => e.StartsWith("Information", StringComparison.Ordinal)
            && e.Contains("GET /api/test/failures/client-abort was cancelled by the client", StringComparison.Ordinal));
        Assert.DoesNotContain(Entries(), e => e.StartsWith("Error", StringComparison.Ordinal) && e.Contains("client-abort", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Genuine_failures_are_still_logged_as_errors()
    {
        var response = await factory.CreateApiClient().GetAsync("/api/test/failures/unhandled");

        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(Entries(), e => e.StartsWith("Error AdminFlow.API.Middleware.GlobalExceptionHandler", StringComparison.Ordinal)
            && e.Contains("/api/test/failures/unhandled", StringComparison.Ordinal));
    }

    private List<string> Entries() => factory.Logs.Entries.ToList();
}
