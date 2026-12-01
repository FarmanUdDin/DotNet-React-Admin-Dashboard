using System.Net;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Users;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Business;

public sealed class UserLookupTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    [Fact]
    public async Task Admin_can_read_one_user_and_unknown_ids_return_404()
    {
        var admin = await BusinessApi.SignInAdminAsync(factory);
        var manager = await factory.CreateUserAsync(RoleNames.Manager);

        var user = await admin.GetJsonAsync<UserDetailsResponse>($"/api/v1/users/{manager.Id}");
        var missing = await admin.GetAsync($"/api/v1/users/{Guid.NewGuid()}");

        Assert.Equal(manager.Email, user.Email);
        Assert.Equal([RoleNames.Manager], user.Roles);
        Assert.True(user.IsActive);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("user.not_found", await missing.GetProblemCodeAsync());
    }

    [Theory]
    [InlineData(RoleNames.Manager)]
    [InlineData(RoleNames.Staff)]
    public async Task Other_roles_cannot_read_user_accounts(string role)
    {
        var api = await BusinessApi.SignInAsync(factory, role);
        var someone = await factory.CreateUserAsync(RoleNames.Staff);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync($"/api/v1/users/{someone.Id}")).StatusCode);
    }
}
