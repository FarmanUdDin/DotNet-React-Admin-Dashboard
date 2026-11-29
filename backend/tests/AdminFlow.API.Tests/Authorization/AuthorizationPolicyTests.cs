using System.Net;
using AdminFlow.API.Authorization;
using AdminFlow.API.Tests.Support;
using AdminFlow.Infrastructure.Identity;

namespace AdminFlow.API.Tests.Authorization;

public sealed class AuthorizationPolicyTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private const string Probe = "/api/test/authorization/";
    private readonly HttpClient _client = factory.CreateApiClient();

    private async Task<string> TokenForAsync(string role)
    {
        var user = await factory.CreateUserAsync(role);
        return (await _client.LoginSuccessfullyAsync(user)).AccessToken;
    }

    public static TheoryData<string, string, HttpStatusCode> Matrix => new()
    {
        // Admin: everything.
        { RoleNames.Admin, AuthorizationPolicies.CanManageUsers, HttpStatusCode.OK },
        { RoleNames.Admin, AuthorizationPolicies.CanManageProducts, HttpStatusCode.OK },
        { RoleNames.Admin, AuthorizationPolicies.CanManageCustomers, HttpStatusCode.OK },
        { RoleNames.Admin, AuthorizationPolicies.CanManageOrders, HttpStatusCode.OK },
        { RoleNames.Admin, AuthorizationPolicies.CanViewReports, HttpStatusCode.OK },
        { RoleNames.Admin, AuthorizationPolicies.CanViewDashboard, HttpStatusCode.OK },

        // Manager: products, categories, customers, orders, reports; not users.
        { RoleNames.Manager, AuthorizationPolicies.CanManageUsers, HttpStatusCode.Forbidden },
        { RoleNames.Manager, AuthorizationPolicies.CanManageProducts, HttpStatusCode.OK },
        { RoleNames.Manager, AuthorizationPolicies.CanManageCustomers, HttpStatusCode.OK },
        { RoleNames.Manager, AuthorizationPolicies.CanManageOrders, HttpStatusCode.OK },
        { RoleNames.Manager, AuthorizationPolicies.CanViewReports, HttpStatusCode.OK },
        { RoleNames.Manager, AuthorizationPolicies.CanViewDashboard, HttpStatusCode.OK },

        // Staff: dashboard, customer viewing and the order workflow only.
        { RoleNames.Staff, AuthorizationPolicies.CanManageUsers, HttpStatusCode.Forbidden },
        { RoleNames.Staff, AuthorizationPolicies.CanManageProducts, HttpStatusCode.Forbidden },
        { RoleNames.Staff, AuthorizationPolicies.CanManageCustomers, HttpStatusCode.Forbidden },
        { RoleNames.Staff, AuthorizationPolicies.CanManageOrders, HttpStatusCode.Forbidden },
        { RoleNames.Staff, AuthorizationPolicies.CanViewReports, HttpStatusCode.Forbidden },
        { RoleNames.Staff, AuthorizationPolicies.CanViewDashboard, HttpStatusCode.OK },
        { RoleNames.Staff, AuthorizationPolicies.CanViewCustomers, HttpStatusCode.OK },
        { RoleNames.Staff, AuthorizationPolicies.CanProcessOrders, HttpStatusCode.OK }
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Roles_get_exactly_their_permitted_access(string role, string policy, HttpStatusCode expected)
    {
        var response = await _client.GetWithTokenAsync(Probe + policy, await TokenForAsync(role));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(AuthorizationPolicies.CanManageUsers)]
    [InlineData(AuthorizationPolicies.CanViewDashboard)]
    [InlineData("fallback")]
    public async Task Anonymous_requests_get_401(string endpoint)
    {
        var response = await _client.GetWithTokenAsync(Probe + endpoint, accessToken: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Forbidden_responses_are_problem_details()
    {
        var response = await _client.GetWithTokenAsync(Probe + AuthorizationPolicies.CanManageUsers, await TokenForAsync(RoleNames.Staff));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Endpoints_without_an_explicit_policy_still_require_authentication()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetWithTokenAsync(Probe + "fallback", await TokenForAsync(RoleNames.Staff))).StatusCode);
    }

    [Fact]
    public async Task Seeded_administrator_can_sign_in_and_manage_users()
    {
        var admin = new TestUser(Guid.Empty, AdminFlowApiFactory.AdminEmail, AdminFlowApiFactory.DefaultPassword);
        var session = await _client.LoginSuccessfullyAsync(admin);

        Assert.Equal([RoleNames.Admin], session.Auth.User.Roles);
        Assert.Equal(HttpStatusCode.OK,
            (await _client.GetWithTokenAsync(Probe + AuthorizationPolicies.CanManageUsers, session.AccessToken)).StatusCode);
    }
}
