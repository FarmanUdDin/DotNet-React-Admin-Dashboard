using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Domain.Enums;
using AdminFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Tests.Authentication;

public sealed class ChangePasswordAndSessionTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private const string NewPassword = "Brand-New-Pa55word!";
    private readonly HttpClient _client = factory.CreateApiClient();

    [Fact]
    public async Task Me_returns_the_signed_in_user_and_roles()
    {
        var user = await factory.CreateUserAsync(RoleNames.Manager);
        var session = await _client.LoginSuccessfullyAsync(user);

        var response = await _client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(user.Id, me!.Id);
        Assert.Equal(user.Email, me.Email);
        Assert.Equal([RoleNames.Manager], me.Roles);
    }

    [Fact]
    public async Task Successful_change_ends_every_session()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await _client.LoginSuccessfullyAsync(user);
        var otherDevice = await _client.LoginSuccessfullyAsync(user);

        var response = await _client.ChangePasswordAsync(session.AccessToken, user.Password, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=thu, 01 jan 1970", response.GetRefreshSetCookie()!, StringComparison.OrdinalIgnoreCase);

        // All refresh tokens are revoked...
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.RefreshAsync(session.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.RefreshAsync(otherDevice.RefreshToken)).StatusCode);
        var reasons = await factory.QueryDbAsync(db => db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == user.Id).Select(t => t.RevocationReason).ToListAsync());
        Assert.All(reasons, r => Assert.Equal(RefreshTokenRevocationReason.PasswordChanged, r));

        // ...existing access tokens stop working because the security stamp changed...
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken)).StatusCode);

        // ...and only the new password works.
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.LoginAsync(user.Email, user.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.LoginAsync(user.Email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Incorrect_current_password_returns_400_and_changes_nothing()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await _client.LoginSuccessfullyAsync(user);

        var response = await _client.ChangePasswordAsync(session.AccessToken, "Wrong-Pa55word!", NewPassword);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("auth.incorrect_password", await response.GetProblemCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await _client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.RefreshAsync(session.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Weak_new_password_is_rejected()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await _client.LoginSuccessfullyAsync(user);

        var response = await _client.ChangePasswordAsync(session.AccessToken, user.Password, "alllowercase1!");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("auth.password_policy", await response.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Confirmation_mismatch_is_rejected()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await _client.LoginSuccessfullyAsync(user);

        var response = await _client.ChangePasswordAsync(session.AccessToken, user.Password, NewPassword, "Other-Pa55word!");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Change_password_requires_authentication()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = "x", newPassword = NewPassword, confirmNewPassword = NewPassword })
        };

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Deactivated_user_is_rejected_on_the_next_request_with_an_unexpired_token()
    {
        var user = await factory.CreateUserAsync(RoleNames.Admin);
        var session = await _client.LoginSuccessfullyAsync(user);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken)).StatusCode);

        await factory.SetActiveAsync(user.Id, isActive: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _client.GetWithTokenAsync("/api/test/authorization/CanManageUsers", session.AccessToken)).StatusCode);
    }
}
