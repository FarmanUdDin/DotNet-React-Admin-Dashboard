using System.Security.Claims;
using AdminFlow.Application.Features.Authentication.Interfaces;
using AdminFlow.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AdminFlow.API.Authentication;

/// <summary>
/// Configures JWT bearer validation from the validated <see cref="JwtOptions"/>.
/// </summary>
internal sealed class ConfigureJwtBearerOptions(IOptions<JwtOptions> jwtOptions)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name == JwtBearerDefaults.AuthenticationScheme)
        {
            Configure(options);
        }
    }

    public void Configure(JwtBearerOptions options)
    {
        var jwt = jwtOptions.Value;

        // Keep claim names exactly as issued ("sub", "role", ...) instead of mapping them to
        // long WS-* URIs, so there is one unambiguous role claim type.
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSigningKeyBytes()),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),
            NameClaimType = AdminFlowClaimTypes.Subject,
            RoleClaimType = AdminFlowClaimTypes.Role
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = ValidateUserSessionAsync
        };
    }

    /// <summary>
    /// After the signature and lifetime checks, rejects tokens whose user was deactivated
    /// or deleted, or whose security stamp changed (for example after a password change).
    /// This costs one primary-key lookup per authenticated request.
    /// </summary>
    private static async Task ValidateUserSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var subject = principal?.FindFirstValue(AdminFlowClaimTypes.Subject);

        if (!Guid.TryParse(subject, out var userId))
        {
            context.Fail("The token has no valid subject.");
            return;
        }

        var validator = context.HttpContext.RequestServices.GetRequiredService<IUserSessionValidator>();
        var stampHash = principal!.FindFirstValue(AdminFlowClaimTypes.SecurityStamp);

        bool valid;
        try
        {
            valid = await validator.IsValidAsync(userId, stampHash, context.HttpContext.RequestAborted);
        }
        catch (Exception) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            // Only when the client went away mid-check (the database provider may report that as a
            // TaskCanceledException or as its own SqlException): fail closed, without logging an error
            // for a request nobody awaits. Any other exception still propagates.
            context.Fail("The request was aborted.");
            return;
        }

        if (!valid)
        {
            context.Fail("The user session is no longer valid.");
        }
    }
}
