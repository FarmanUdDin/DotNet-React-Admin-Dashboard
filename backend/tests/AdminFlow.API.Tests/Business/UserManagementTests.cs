using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Users;
using AdminFlow.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AdminFlow.API.Tests.Business;

public sealed class UserManagementTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private const string NewPassword = "Invited-Pa55word!";

    private async Task<CreatedUserResponse> InviteAsync(BusinessApi admin, params string[] roles)
    {
        var response = await admin.PostAsync("/api/v1/users", new
        {
            firstName = "Invited",
            lastName = "Person",
            email = $"invited-{BusinessApi.Unique()}@adminflow.test",
            roles
        });

        return await BusinessApi.ReadCreatedAsync<CreatedUserResponse>(response);
    }

    private Task<HttpResponseMessage> SetupPasswordAsync(string email, string token, string password = NewPassword) =>
        factory.CreateApiClient().PostAsJsonAsync("/api/v1/auth/setup-password", new
        {
            email, token, newPassword = password, confirmNewPassword = password
        });

    [Fact]
    public async Task Admin_creates_a_user_who_completes_setup_and_signs_in()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var created = await InviteAsync(admin, RoleNames.Manager);

        Assert.Equal([RoleNames.Manager], created.User.Roles);
        Assert.True(created.User.IsActive);
        Assert.False(string.IsNullOrWhiteSpace(created.PasswordSetup.Token));
        Assert.True(created.PasswordSetup.ExpiresAtUtc > DateTime.UtcNow.AddHours(71));

        // No password exists yet, so the account cannot sign in.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.CreateApiClient().LoginAsync(created.User.Email, NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SetupPasswordAsync(created.User.Email, created.PasswordSetup.Token)).StatusCode);

        var session = await factory.CreateApiClient().LoginSuccessfullyAsync(new TestUser(created.User.Id, created.User.Email, NewPassword));
        Assert.Equal([RoleNames.Manager], session.Auth.User.Roles);

        // The token is single-use: setting the password rotated the security stamp.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await SetupPasswordAsync(created.User.Email, created.PasswordSetup.Token, "Another-Pa55word!")).StatusCode);
    }

    [Fact]
    public async Task Create_response_never_contains_password_material()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var response = await admin.PostAsync("/api/v1/users", new
        {
            firstName = "No", lastName = "Secrets", email = $"nosecrets-{BusinessApi.Unique()}@adminflow.test"
        });

        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("password\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Staff\"", json, StringComparison.Ordinal); // default role
    }

    [Fact]
    public async Task Setup_password_errors_are_generic_and_policy_is_enforced()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var created = await InviteAsync(admin);

        var unknownEmail = await SetupPasswordAsync("nobody@adminflow.test", created.PasswordSetup.Token);
        var badToken = await SetupPasswordAsync(created.User.Email, "not-a-real-token");
        Assert.Equal(HttpStatusCode.BadRequest, unknownEmail.StatusCode);
        Assert.Equal(await unknownEmail.GetProblemCodeAsync(), await badToken.GetProblemCodeAsync());

        var weak = await SetupPasswordAsync(created.User.Email, created.PasswordSetup.Token, "alllowercase1!");
        Assert.Equal("auth.password_policy", await weak.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Duplicate_email_and_unknown_roles_are_rejected()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var duplicate = await admin.PostAsync("/api/v1/users", new
        {
            firstName = "Dup", lastName = "Admin", email = AdminFlowApiFactory.AdminEmail.ToUpperInvariant()
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("user.duplicate_email", await duplicate.GetProblemCodeAsync());

        var unknownRole = await admin.PostAsync("/api/v1/users", new
        {
            firstName = "X", lastName = "Y", email = $"x-{BusinessApi.Unique()}@adminflow.test", roles = new[] { "SuperAdmin" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknownRole.StatusCode);
    }

    [Fact]
    public async Task Listing_supports_pagination_search_role_and_status_filters()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var managers = new List<CreatedUserResponse>();
        for (var i = 0; i < 3; i++)
        {
            managers.Add(await InviteAsync(admin, RoleNames.Manager));
        }

        var page = await admin.GetJsonAsync<PagedResult<UserDetailsResponse>>("/api/v1/users?role=manager&pageSize=2&sortBy=createdAt");
        Assert.True(page.TotalCount >= 3);
        Assert.Equal(2, page.Items.Count);
        Assert.All(page.Items, u => Assert.Contains(RoleNames.Manager, u.Roles));

        var search = await admin.GetJsonAsync<PagedResult<UserDetailsResponse>>(
            $"/api/v1/users?search={Uri.EscapeDataString(managers[0].User.Email)}");
        Assert.Equal(managers[0].User.Id, Assert.Single(search.Items).Id);

        await admin.PatchAsync($"/api/v1/users/{managers[1].User.Id}/status", new { isActive = false });
        var inactive = await admin.GetJsonAsync<PagedResult<UserDetailsResponse>>("/api/v1/users?isActive=false&pageSize=100");
        Assert.Contains(inactive.Items, u => u.Id == managers[1].User.Id);
        Assert.All(inactive.Items, u => Assert.False(u.IsActive));
    }

    [Fact]
    public async Task Role_change_takes_effect_immediately_and_old_tokens_stop_working()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var client = factory.CreateApiClient();
        var session = await client.LoginSuccessfullyAsync(user);

        var response = await admin.PutAsync($"/api/v1/users/{user.Id}/roles", new { roles = new[] { "manager" } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([RoleNames.Manager], (await response.Content.ReadFromJsonAsync<UserDetailsResponse>(BusinessApi.Json))!.Roles);

        // The old access token (with the Staff role) is rejected...
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetWithTokenAsync("/api/v1/auth/me", session.AccessToken)).StatusCode);

        // ...and the refreshed token carries the new role.
        var refreshed = await Session.FromAsync(await client.RefreshAsync(session.RefreshToken));
        Assert.Equal([RoleNames.Manager], refreshed.Auth.User.Roles);
    }

    [Fact]
    public async Task Admin_cannot_lock_themselves_out()
    {
        var adminUser = await factory.CreateUserAsync(RoleNames.Admin);
        var admin = await BusinessApi.SignInAsync(factory, adminUser);

        var deactivateSelf = await admin.PatchAsync($"/api/v1/users/{adminUser.Id}/status", new { isActive = false });
        var demoteSelf = await admin.PutAsync($"/api/v1/users/{adminUser.Id}/roles", new { roles = new[] { RoleNames.Staff } });

        Assert.Equal(HttpStatusCode.Conflict, deactivateSelf.StatusCode);
        Assert.Equal("user.self_lockout", await deactivateSelf.GetProblemCodeAsync());
        Assert.Equal(HttpStatusCode.Conflict, demoteSelf.StatusCode);

        // Adding a role to yourself while keeping Admin is fine.
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PutAsync($"/api/v1/users/{adminUser.Id}/roles", new { roles = new[] { RoleNames.Admin, RoleNames.Manager } })).StatusCode);
    }

    [Fact]
    public async Task The_last_active_administrator_cannot_be_deactivated_or_demoted()
    {
        // Through the API an acting administrator is always another active admin, so this rule
        // guards concurrent requests (verified on SQL Server). Here it is exercised directly.
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IUserManagementService>();
        var admins = await service.ListAsync(new UserListQuery { Role = RoleNames.Admin, IsActive = true, PageSize = 100 }, CancellationToken.None);

        // Deactivate every admin except the seeded one (from a fictional acting id), then try the last one.
        var seeded = admins.Items.Single(u => u.Email == AdminFlowApiFactory.AdminEmail);
        foreach (var other in admins.Items.Where(u => u.Id != seeded.Id))
        {
            await service.SetStatusAsync(other.Id, new UpdateStatusRequest { IsActive = false }, seeded.Id, CancellationToken.None);
        }

        var actor = Guid.NewGuid();
        var deactivate = await service.SetStatusAsync(seeded.Id, new UpdateStatusRequest { IsActive = false }, actor, CancellationToken.None);
        var demote = await service.SetRolesAsync(seeded.Id, new UpdateUserRolesRequest { Roles = [RoleNames.Staff] }, actor, CancellationToken.None);

        Assert.Equal(UserErrors.LastActiveAdministrator, deactivate.Error);
        Assert.Equal(UserErrors.LastActiveAdministrator, demote.Error);
    }

    [Fact]
    public async Task Deactivated_user_loses_access_immediately()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var user = await factory.CreateUserAsync(RoleNames.Manager);
        var client = factory.CreateApiClient();
        var session = await client.LoginSuccessfullyAsync(user);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/v1/users/{user.Id}/status", new { isActive = false })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetWithTokenAsync("/api/v1/products", session.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RefreshAsync(session.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Update_changes_details_and_rejects_taken_emails()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var created = await InviteAsync(admin);
        var newEmail = $"renamed-{BusinessApi.Unique()}@adminflow.test";

        var response = await admin.PutAsync($"/api/v1/users/{created.User.Id}", new { firstName = "Re", lastName = "Named", email = newEmail });
        var updated = await response.Content.ReadFromJsonAsync<UserDetailsResponse>(BusinessApi.Json);
        Assert.Equal(newEmail, updated!.Email);

        var taken = await admin.PutAsync($"/api/v1/users/{created.User.Id}", new { firstName = "Re", lastName = "Named", email = AdminFlowApiFactory.AdminEmail });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task Roles_endpoint_lists_seeded_roles_with_counts()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);

        var roles = await admin.GetJsonAsync<List<RoleResponse>>("/api/v1/roles");

        Assert.Equal([RoleNames.Admin, RoleNames.Manager, RoleNames.Staff], roles.Select(r => r.Name));
        Assert.True(roles.Single(r => r.Name == RoleNames.Admin).UserCount >= 1);
    }

    [Theory]
    [InlineData(RoleNames.Manager)]
    [InlineData(RoleNames.Staff)]
    public async Task Only_admins_can_manage_users_and_roles(string role)
    {
        var api = await BusinessApi.SignInAsync(factory, role);
        var me = await factory.CreateUserAsync(RoleNames.Staff);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await api.PutAsync($"/api/v1/users/{me.Id}/roles", new { roles = new[] { RoleNames.Admin } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await api.PostAsync("/api/v1/users", new { firstName = "A", lastName = "B", email = "a@adminflow.test", roles = new[] { RoleNames.Admin } })).StatusCode);
    }
}
