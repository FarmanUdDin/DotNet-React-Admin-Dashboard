using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Application.Features.Authentication.DTOs;
using AdminFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.API.Tests.Authentication;

public sealed class RegistrationTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private readonly HttpClient _client = factory.CreateApiClient();

    private static object Body(
        string? email = null,
        string password = AdminFlowApiFactory.DefaultPassword,
        string? confirm = null) => new
        {
            firstName = "New",
            lastName = "Person",
            email = email ?? $"new-{Guid.NewGuid():N}@adminflow.test",
            password,
            confirmPassword = confirm ?? password
        };

    [Fact]
    public async Task Valid_registration_creates_a_staff_user()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.NotNull(user);
        Assert.Equal([RoleNames.Staff], user.Roles);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Fact]
    public async Task Response_contains_no_identity_secrets()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body());
        var json = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(AdminFlowApiFactory.DefaultPassword, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Supplied_roles_are_ignored_and_staff_is_assigned()
    {
        var email = $"sneaky-{Guid.NewGuid():N}@adminflow.test";
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Sneaky",
            lastName = "User",
            email,
            password = AdminFlowApiFactory.DefaultPassword,
            confirmPassword = AdminFlowApiFactory.DefaultPassword,
            roles = new[] { RoleNames.Admin },
            role = RoleNames.Admin
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var roles = await factory.QueryDbAsync(db =>
            (from u in db.Users
             join ur in db.UserRoles on u.Id equals ur.UserId
             join r in db.Roles on ur.RoleId equals r.Id
             where u.Email == email
             select r.Name).ToListAsync());

        Assert.Equal([RoleNames.Staff], roles);
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        var email = $"dup-{Guid.NewGuid():N}@adminflow.test";
        await _client.PostAsJsonAsync("/api/v1/auth/register", Body(email));

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body(email.ToUpperInvariant()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("auth.duplicate_email", await response.GetProblemCodeAsync());
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task Invalid_email_returns_400(string email)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body(email));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Email", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("alllowercase1!")]
    [InlineData("NoDigitsHere!")]
    [InlineData("NoSymbols123")]
    [InlineData("ALLUPPERCASE1!")]
    public async Task Weak_password_returns_400_with_policy_errors(string password)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body(password: password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("auth.password_policy", await response.GetProblemCodeAsync());
    }

    [Fact]
    public async Task Too_short_password_is_rejected_by_input_validation()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", Body(password: "Ab1!"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Password_confirmation_mismatch_returns_400()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register", Body(confirm: "Different-Pa55word!"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ConfirmPassword", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}

public sealed class RegistrationDisabledFactory : AdminFlowApiFactory
{
    protected override IDictionary<string, string?> Settings =>
        new Dictionary<string, string?> { ["Registration:Enabled"] = "false" };
}

public sealed class RegistrationDisabledTests(RegistrationDisabledFactory factory)
    : IClassFixture<RegistrationDisabledFactory>
{
    [Fact]
    public async Task Registration_is_forbidden_when_disabled()
    {
        var response = await factory.CreateApiClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "A",
            lastName = "B",
            email = "a@adminflow.test",
            password = AdminFlowApiFactory.DefaultPassword,
            confirmPassword = AdminFlowApiFactory.DefaultPassword
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.registration_disabled", await response.GetProblemCodeAsync());
    }
}
