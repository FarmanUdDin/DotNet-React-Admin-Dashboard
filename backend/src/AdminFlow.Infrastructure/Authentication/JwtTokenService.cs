using AdminFlow.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>A signed access token and its UTC expiry.</summary>
internal sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

/// <summary>
/// Creates HMAC-SHA256 signed JWT access tokens.
/// </summary>
internal sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private static readonly JsonWebTokenHandler TokenHandler = new() { SetDefaultTimesOnTokenCreation = false };

    public AccessToken CreateAccessToken(ApplicationUser user, IReadOnlyCollection<string> roles)
    {
        ArgumentNullException.ThrowIfNull(user);

        var settings = options.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(settings.AccessTokenExpirationMinutes);

        var claims = new Dictionary<string, object>
        {
            [AdminFlowClaimTypes.Subject] = user.Id.ToString(),
            [AdminFlowClaimTypes.JwtId] = Guid.NewGuid().ToString(),
            [AdminFlowClaimTypes.Email] = user.Email ?? string.Empty,
            [AdminFlowClaimTypes.SecurityStamp] = TokenHashing.HashSecurityStamp(user.SecurityStamp)
        };

        if (roles.Count > 0)
        {
            // A single "role" claim holding a JSON array; JwtBearer maps each element to one role claim.
            claims[AdminFlowClaimTypes.Role] = roles.Distinct(StringComparer.Ordinal).ToArray();
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Claims = claims,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(settings.GetSigningKeyBytes()),
                SecurityAlgorithms.HmacSha256)
        };

        return new AccessToken(TokenHandler.CreateToken(descriptor), expires);
    }
}
