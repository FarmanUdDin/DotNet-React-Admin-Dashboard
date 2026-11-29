using System.Net;
using AdminFlow.API.Tests.Support;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Tests.Authentication;

public sealed class RefreshAndLogoutTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private readonly HttpClient _client = factory.CreateApiClient();

    private async Task<(TestUser User, Session Session)> SignInAsync(string role = RoleNames.Staff)
    {
        var user = await factory.CreateUserAsync(role);
        return (user, await _client.LoginSuccessfullyAsync(user));
    }

    [Fact]
    public async Task Refresh_returns_a_new_access_token_and_rotates_the_cookie()
    {
        var (user, session) = await SignInAsync();

        var response = await _client.RefreshAsync(session.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await Session.FromAsync(response);
        Assert.NotEqual(session.RefreshToken, refreshed.RefreshToken);
        Assert.NotEqual(session.AccessToken, refreshed.AccessToken);
        Assert.Equal(user.Id, refreshed.Auth.User.Id);
        Assert.Contains("httponly", refreshed.SetCookieHeader, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.OK, (await _client.GetWithTokenAsync("/api/v1/auth/me", refreshed.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Rotated_token_can_be_used_again_for_the_next_refresh()
    {
        var (_, session) = await SignInAsync();

        var first = await Session.FromAsync(await _client.RefreshAsync(session.RefreshToken));
        var second = await _client.RefreshAsync(first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_is_rejected_and_revokes_the_whole_session()
    {
        var (_, session) = await SignInAsync();
        var rotated = await Session.FromAsync(await _client.RefreshAsync(session.RefreshToken));

        var reuse = await _client.RefreshAsync(session.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("auth.refresh_token_reused", await reuse.GetProblemCodeAsync());
        Assert.Contains("expires=thu, 01 jan 1970", reuse.GetRefreshSetCookie()!, StringComparison.OrdinalIgnoreCase);

        // The legitimate successor is revoked as well: the user must sign in again.
        var successor = await _client.RefreshAsync(rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, successor.StatusCode);
    }

    [Fact]
    public async Task Reuse_does_not_affect_the_users_other_sessions()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var laptop = await _client.LoginSuccessfullyAsync(user);
        var phone = await _client.LoginSuccessfullyAsync(user);

        await _client.RefreshAsync(laptop.RefreshToken);
        await _client.RefreshAsync(laptop.RefreshToken); // reuse: revokes the laptop family only

        Assert.Equal(HttpStatusCode.OK, (await _client.RefreshAsync(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Missing_or_unknown_refresh_token_returns_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.RefreshAsync(null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.RefreshAsync("bm90LWEtcmVhbC10b2tlbg")).StatusCode);
    }

    [Fact]
    public async Task Refresh_for_an_inactive_user_is_rejected()
    {
        var (user, session) = await SignInAsync();
        await factory.SetActiveAsync(user.Id, isActive: false);

        var response = await _client.RefreshAsync(session.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_the_csrf_header_is_rejected()
    {
        var (_, session) = await SignInAsync();

        var response = await _client.RefreshAsync(session.RefreshToken, includeCsrfHeader: false);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("csrf.missing_header", await response.GetProblemCodeAsync());

        // The token was not consumed.
        Assert.Equal(HttpStatusCode.OK, (await _client.RefreshAsync(session.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_from_an_untrusted_origin_is_rejected()
    {
        var (_, session) = await SignInAsync();

        var response = await _client.RefreshAsync(session.RefreshToken, origin: "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("csrf.untrusted_origin", await response.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Refresh_from_the_frontend_origin_is_allowed()
    {
        var (_, session) = await SignInAsync();

        var response = await _client.RefreshAsync(session.RefreshToken, origin: AdminFlowApiFactory.FrontendOrigin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Database_stores_only_hashes_never_raw_tokens()
    {
        var (user, session) = await SignInAsync();
        var rotated = await Session.FromAsync(await _client.RefreshAsync(session.RefreshToken));

        var stored = await factory.QueryDbAsync(db => db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == user.Id).ToListAsync());

        Assert.Equal(2, stored.Count);
        foreach (var raw in new[] { session.RefreshToken, rotated.RefreshToken })
        {
            Assert.DoesNotContain(stored, t => t.TokenHash == raw || t.ReplacedByTokenHash == raw);
        }

        Assert.All(stored, t => Assert.Matches("^[0-9A-F]{64}$", t.TokenHash));
    }

    [Fact]
    public async Task Logout_revokes_the_token_and_clears_the_cookie()
    {
        var (user, session) = await SignInAsync();

        var logout = await _client.LogoutAsync(session.RefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = logout.GetRefreshSetCookie();
        Assert.NotNull(cleared);
        Assert.Contains("expires=thu, 01 jan 1970", cleared, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", cleared, StringComparison.OrdinalIgnoreCase);

        var reason = await factory.QueryDbAsync(db => db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == user.Id).Select(t => t.RevocationReason).SingleAsync());
        Assert.Equal(RefreshTokenRevocationReason.Logout, reason);

        var afterLogout = await _client.RefreshAsync(session.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);

        // A logged-out session is not treated as token theft.
        Assert.Equal("auth.invalid_refresh_token", await afterLogout.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Repeated_logout_and_logout_without_a_cookie_succeed()
    {
        var (_, session) = await SignInAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await _client.LogoutAsync(session.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.LogoutAsync(session.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.LogoutAsync(null)).StatusCode);
    }

    [Fact]
    public async Task Logout_requires_the_csrf_header()
    {
        var (_, session) = await SignInAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        request.Headers.Add("Cookie", $"{AuthApi.RefreshCookieName}={session.RefreshToken}");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}

/// <summary>Uses its own factory because it moves the shared clock.</summary>
public sealed class RefreshExpiryTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var client = factory.CreateApiClient();
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await client.LoginSuccessfullyAsync(user);

        factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        try
        {
            var response = await client.RefreshAsync(session.RefreshToken);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("auth.invalid_refresh_token", await response.GetProblemCodeAsync());
        }
        finally
        {
            factory.Clock.Advance(-(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1)));
        }
    }

    [Fact]
    public async Task Rotation_does_not_extend_the_session_beyond_its_absolute_lifetime()
    {
        var client = factory.CreateApiClient();
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await client.LoginSuccessfullyAsync(user);

        var advanced = TimeSpan.Zero;
        try
        {
            factory.Clock.Advance(TimeSpan.FromDays(6));
            advanced += TimeSpan.FromDays(6);
            var rotated = await Session.FromAsync(await client.RefreshAsync(session.RefreshToken));

            factory.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
            advanced += TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1);

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(rotated.RefreshToken)).StatusCode);
        }
        finally
        {
            factory.Clock.Advance(-advanced);
        }
    }
}
