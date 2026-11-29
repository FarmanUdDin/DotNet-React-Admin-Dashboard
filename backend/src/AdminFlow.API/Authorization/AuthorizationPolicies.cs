using AdminFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;

namespace AdminFlow.API.Authorization;

/// <summary>
/// Central authorization policies. Endpoints reference a policy name, never a role list,
/// so the role-to-permission mapping lives in one place.
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>User and role administration. Admin only.</summary>
    public const string CanManageUsers = nameof(CanManageUsers);

    /// <summary>Create, update and delete products and categories.</summary>
    public const string CanManageProducts = nameof(CanManageProducts);

    /// <summary>Read products and categories (Staff included).</summary>
    public const string CanViewProducts = nameof(CanViewProducts);

    /// <summary>Create, update and delete customers.</summary>
    public const string CanManageCustomers = nameof(CanManageCustomers);

    /// <summary>Read customers (Staff included).</summary>
    public const string CanViewCustomers = nameof(CanViewCustomers);

    /// <summary>Full order management, including cancellation and pricing.</summary>
    public const string CanManageOrders = nameof(CanManageOrders);

    /// <summary>The permitted day-to-day order workflow (create and progress orders). Staff included.</summary>
    public const string CanProcessOrders = nameof(CanProcessOrders);

    public const string CanViewDashboard = nameof(CanViewDashboard);

    public const string CanViewReports = nameof(CanViewReports);

    public static IServiceCollection AddAdminFlowAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            // Secure by default: any endpoint without [AllowAnonymous] requires an authenticated user.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(CanManageUsers, policy => policy.RequireRole(RoleNames.Admin))
            .AddPolicy(CanManageProducts, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager))
            .AddPolicy(CanViewProducts, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager, RoleNames.Staff))
            .AddPolicy(CanManageCustomers, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager))
            .AddPolicy(CanViewCustomers, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager, RoleNames.Staff))
            .AddPolicy(CanManageOrders, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager))
            .AddPolicy(CanProcessOrders, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager, RoleNames.Staff))
            .AddPolicy(CanViewDashboard, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager, RoleNames.Staff))
            .AddPolicy(CanViewReports, policy => policy.RequireRole(RoleNames.Admin, RoleNames.Manager));

        return services;
    }
}
