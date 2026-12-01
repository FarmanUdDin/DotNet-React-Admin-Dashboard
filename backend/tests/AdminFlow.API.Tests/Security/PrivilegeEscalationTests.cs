using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Business;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Security;

/// <summary>
/// Direct API attempts to gain privileges, bypassing the UI. Identity always comes from the
/// validated token; nothing a client sends can name another user or add a role.
/// </summary>
public sealed class PrivilegeEscalationTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Theory]
    [InlineData(RoleNames.Manager)]
    [InlineData(RoleNames.Staff)]
    public async Task Non_admins_cannot_grant_themselves_admin(string role)
    {
        var user = await factory.CreateUserAsync(role);
        var api = await BusinessApi.SignInAsync(factory, user);

        var response = await api.PutAsync($"/api/v1/users/{user.Id}/roles", new { roles = new[] { RoleNames.Admin } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var me = await api.GetJsonAsync<UserResponse>("/api/v1/auth/me");
        Assert.Equal([role], me.Roles);
    }

    [Theory]
    [InlineData(RoleNames.Manager)]
    [InlineData(RoleNames.Staff)]
    public async Task Non_admins_cannot_create_admins_or_issue_password_setup_tokens(string role)
    {
        var api = await BusinessApi.SignInAsync(factory, role);
        var victim = await factory.CreateUserAsync(RoleNames.Staff);

        var create = await api.PostAsync("/api/v1/users", new
        {
            firstName = "Sneaky",
            lastName = "Admin",
            email = $"sneaky-{BusinessApi.Unique()}@adminflow.test",
            roles = new[] { RoleNames.Admin }
        });
        var setupToken = await api.PostAsync($"/api/v1/users/{victim.Id}/password-setup", new { });
        var reactivate = await api.PatchAsync($"/api/v1/users/{victim.Id}/status", new { isActive = true });

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, setupToken.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reactivate.StatusCode);
    }

    [Fact]
    public async Task Identity_comes_from_the_token_not_from_client_supplied_ids()
    {
        var alice = await factory.CreateUserAsync(RoleNames.Staff);
        var bob = await factory.CreateUserAsync(RoleNames.Admin);
        var client = factory.CreateApiClient();
        var session = await client.LoginSuccessfullyAsync(alice);

        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/auth/me?userId={bob.Id}&id={bob.Id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        request.Headers.Add("X-User-Id", bob.Id.ToString());
        var response = await client.SendAsync(request);

        var me = await response.Content.ReadFromJsonAsync<UserResponse>(BusinessApi.Json);
        Assert.Equal(alice.Id, me!.Id);
        Assert.Equal([RoleNames.Staff], me.Roles);
    }

    [Fact]
    public async Task Changing_a_password_affects_only_the_signed_in_user()
    {
        var alice = await factory.CreateUserAsync(RoleNames.Staff);
        var bob = await factory.CreateUserAsync(RoleNames.Staff);
        var client = factory.CreateApiClient();
        var session = await client.LoginSuccessfullyAsync(alice);

        // There is no way to name a target user; extra fields are ignored.
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new
            {
                userId = bob.Id,
                email = bob.Email,
                currentPassword = alice.Password,
                newPassword = "Brand-New-Pa55!",
                confirmNewPassword = "Brand-New-Pa55!"
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);

        // Bob's password is unchanged; Alice's changed.
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginAsync(bob.Email, bob.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateApiClient().LoginAsync(alice.Email, alice.Password)).StatusCode);
    }

    [Fact]
    public async Task Inactive_accounts_cannot_sign_in_or_use_an_existing_token()
    {
        var user = await factory.CreateUserAsync(RoleNames.Manager);
        var api = await BusinessApi.SignInAsync(factory, user);

        await factory.SetActiveAsync(user.Id, false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.PostAsync("/api/v1/categories", new { name = "Blocked" })).StatusCode);
        // Correct credentials for an inactive account: 403 with a specific code, and no session.
        var login = await factory.CreateApiClient().LoginAsync(user.Email, user.Password);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("auth.account_inactive", await login.GetProblemCodeAsync());
        Assert.Null(login.GetRefreshSetCookie());
    }
}
