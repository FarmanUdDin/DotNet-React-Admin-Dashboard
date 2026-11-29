using System.Net;
using System.Text.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Infrastructure.Identity;
using Microsoft.IdentityModel.JsonWebTokens;

namespace AdminFlow.API.Tests.Authentication;

public sealed class LoginTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private readonly HttpClient _client = factory.CreateApiClient();

    [Fact]
    public async Task Valid_login_returns_access_token_user_and_secure_refresh_cookie()
    {
        var user = await factory.CreateUserAsync(RoleNames.Manager);

        var response = await _client.LoginAsync(user.Email, user.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await Session.FromAsync(response);

        Assert.Equal("Bearer", session.Auth.TokenType);
        Assert.Equal(user.Id, session.Auth.User.Id);
        Assert.Equal([RoleNames.Manager], session.Auth.User.Roles);
        Assert.True(session.Auth.ExpiresAtUtc > DateTime.UtcNow);

        var cookie = session.SetCookieHeader.ToLowerInvariant();
        Assert.Contains("httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("secure", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/api/v1/auth", cookie, StringComparison.Ordinal);
        Assert.DoesNotContain("domain=", cookie, StringComparison.Ordinal);
        Assert.Contains("expires=", cookie, StringComparison.Ordinal);

        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refresh_token_is_never_in_the_response_body()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var response = await _client.LoginAsync(user.Email, user.Password);

        var body = await response.Content.ReadAsStringAsync();
        var refreshToken = response.GetRefreshCookieValue()!;

        Assert.DoesNotContain(refreshToken, body, StringComparison.Ordinal);
        Assert.DoesNotContain("refreshToken", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Access_token_has_the_expected_claims()
    {
        var user = await factory.CreateUserAsync(RoleNames.Manager);
        var session = await _client.LoginSuccessfullyAsync(user);

        var jwt = new JsonWebToken(session.AccessToken);

        Assert.Equal("HS256", jwt.Alg);
        Assert.Equal(AdminFlowApiFactory.Issuer, jwt.Issuer);
        Assert.Equal([AdminFlowApiFactory.Audience], jwt.Audiences);
        Assert.Equal(user.Id.ToString(), jwt.Subject);
        Assert.Equal(user.Email, jwt.GetClaim("email").Value);
        Assert.True(Guid.TryParse(jwt.Id, out _));
        Assert.NotEqual(default, jwt.IssuedAt);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.IssuedAt);
        Assert.Equal([RoleNames.Manager], jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.False(jwt.TryGetClaim("SecurityStamp", out _));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_401_response()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);

        var wrongPassword = await _client.LoginAsync(user.Email, "Wrong-Pa55word!");
        var unknownEmail = await _client.LoginAsync($"nobody-{Guid.NewGuid():N}@adminflow.test", "Wrong-Pa55word!");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await TitleAndCodeAsync(wrongPassword), await TitleAndCodeAsync(unknownEmail));
        Assert.Null(wrongPassword.GetRefreshSetCookie());
    }

    [Fact]
    public async Task Inactive_user_cannot_sign_in()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff, isActive: false);

        var response = await _client.LoginAsync(user.Email, user.Password);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.account_inactive", await response.GetProblemCodeAsync());
        Assert.Null(response.GetRefreshSetCookie());
    }

    [Fact]
    public async Task Inactive_user_with_wrong_password_gets_the_generic_401()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff, isActive: false);

        var response = await _client.LoginAsync(user.Email, "Wrong-Pa55word!");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Account_locks_after_five_failures_even_for_the_correct_password()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.LoginAsync(user.Email, "Wrong-Pa55word!")).StatusCode);
        }

        var locked = await _client.LoginAsync(user.Email, user.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal("auth.invalid_credentials", await locked.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Successful_login_resets_the_failure_count()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await _client.LoginAsync(user.Email, "Wrong-Pa55word!");
        }

        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(user.Email, user.Password)).StatusCode);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await _client.LoginAsync(user.Email, "Wrong-Pa55word!");
        }

        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(user.Email, user.Password)).StatusCode);
    }

    [Fact]
    public async Task Invalid_login_input_returns_validation_problem()
    {
        var response = await _client.LoginAsync("not-an-email", "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private static async Task<string> TitleAndCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return $"{document.RootElement.GetProperty("title").GetString()}|{document.RootElement.GetProperty("code").GetString()}";
    }
}
