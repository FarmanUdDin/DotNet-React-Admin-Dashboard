using System.Net;
using System.Net.Http.Json;
using AdminFlow.API.Tests.Support;
using AdminFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;

namespace AdminFlow.API.Tests.Authorization;

public sealed class BusinessEndpointAuthorizationTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private static readonly string[] AnonymousRoutes =
    [
        "api/v1/health",
        "api/v1/auth/register",
        "api/v1/auth/login",
        "api/v1/auth/refresh",
        "api/v1/auth/logout",
        "api/v1/auth/setup-password"
    ];

    /// <summary>Discovers every API endpoint, so a new endpoint without authorization fails this test.</summary>
    [Fact]
    public async Task Every_business_endpoint_rejects_anonymous_requests()
    {
        var provider = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var endpoints = provider.ApiDescriptionGroups.Items
            .SelectMany(g => g.Items)
            .Where(d => d.RelativePath is not null
                && !d.RelativePath.StartsWith("api/test", StringComparison.Ordinal)
                && !AnonymousRoutes.Contains(d.RelativePath))
            .Select(d => (Method: d.HttpMethod!, Path: d.RelativePath!.Replace("{id}", Guid.NewGuid().ToString())))
            .ToList();

        Assert.True(endpoints.Count >= 30, $"Only {endpoints.Count} endpoints discovered.");

        var client = factory.CreateApiClient();
        foreach (var (method, path) in endpoints)
        {
            var request = new HttpRequestMessage(new HttpMethod(method), "/" + path);
            if (method is "POST" or "PUT" or "PATCH")
            {
                request.Content = JsonContent.Create(new { });
            }

            var response = await client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} /{path} returned {(int)response.StatusCode} for an anonymous request.");
        }
    }

    public static TheoryData<string, string, string, HttpStatusCode> Matrix => new()
    {
        // Staff: read catalog and customers, process orders, view dashboard; nothing else.
        { RoleNames.Staff, "GET", "/api/v1/products", HttpStatusCode.OK },
        { RoleNames.Staff, "GET", "/api/v1/categories", HttpStatusCode.OK },
        { RoleNames.Staff, "GET", "/api/v1/customers", HttpStatusCode.OK },
        { RoleNames.Staff, "GET", "/api/v1/orders", HttpStatusCode.OK },
        { RoleNames.Staff, "GET", "/api/v1/dashboard/summary", HttpStatusCode.OK },
        { RoleNames.Staff, "POST", "/api/v1/products", HttpStatusCode.Forbidden },
        { RoleNames.Staff, "POST", "/api/v1/categories", HttpStatusCode.Forbidden },
        { RoleNames.Staff, "POST", "/api/v1/customers", HttpStatusCode.Forbidden },
        { RoleNames.Staff, "GET", "/api/v1/users", HttpStatusCode.Forbidden },

        // Manager: manages catalog, customers and orders; no user administration.
        { RoleNames.Manager, "POST", "/api/v1/products", HttpStatusCode.BadRequest },   // authorized; empty body fails validation
        { RoleNames.Manager, "POST", "/api/v1/categories", HttpStatusCode.BadRequest },
        { RoleNames.Manager, "POST", "/api/v1/customers", HttpStatusCode.BadRequest },
        { RoleNames.Manager, "GET", "/api/v1/dashboard/summary", HttpStatusCode.OK },
        { RoleNames.Manager, "GET", "/api/v1/users", HttpStatusCode.Forbidden },
        { RoleNames.Manager, "GET", "/api/v1/roles", HttpStatusCode.Forbidden },

        // Admin: everything.
        { RoleNames.Admin, "GET", "/api/v1/users", HttpStatusCode.OK },
        { RoleNames.Admin, "GET", "/api/v1/roles", HttpStatusCode.OK },
        { RoleNames.Admin, "POST", "/api/v1/products", HttpStatusCode.BadRequest },
        { RoleNames.Admin, "GET", "/api/v1/dashboard/top-products", HttpStatusCode.OK }
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Roles_get_their_documented_access(string role, string method, string path, HttpStatusCode expected)
    {
        var api = await BusinessApi.SignInAsync(factory, role);
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
        {
            request.Content = JsonContent.Create(new { });
        }

        var response = await api.Client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
    }
}
