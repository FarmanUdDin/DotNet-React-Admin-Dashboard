using System.Net;
using System.Security.Cryptography;
using AdminFlow.API.Tests.Support;
using AdminFlow.Infrastructure.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AdminFlow.API.Tests.Authentication;

/// <summary>
/// Every forged token copies the claims of a genuine token (valid user, valid security
/// stamp hash) and changes exactly one property, so a rejection proves that property is validated.
/// </summary>
public sealed class JwtValidationTests(AdminFlowApiFactory factory) : IClassFixture<AdminFlowApiFactory>
{
    private const string MeUrl = "/api/v1/auth/me";
    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false };

    private readonly HttpClient _client = factory.CreateApiClient();

    private async Task<JsonWebToken> GenuineTokenAsync()
    {
        var user = await factory.CreateUserAsync(RoleNames.Staff);
        var session = await _client.LoginSuccessfullyAsync(user);
        return new JsonWebToken(session.AccessToken);
    }

    private string Forge(
        JsonWebToken source,
        byte[]? key = null,
        string? issuer = null,
        string? audience = null,
        DateTime? issuedAt = null,
        DateTime? expires = null,
        bool sign = true,
        string? subject = null)
    {
        var claims = source.Claims
            .Where(c => c.Type is "sub" or "email" or "sst" or "jti" or "role")
            .GroupBy(c => c.Type)
            .ToDictionary(g => g.Key, g => g.Count() > 1 ? g.Select(c => c.Value).ToArray() : (object)g.First().Value);

        if (subject is not null)
        {
            claims["sub"] = subject;
        }

        var now = issuedAt ?? DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? AdminFlowApiFactory.Issuer,
            Audience = audience ?? AdminFlowApiFactory.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires ?? now.AddMinutes(15),
            Claims = claims,
            SigningCredentials = sign
                ? new SigningCredentials(
                    new SymmetricSecurityKey(key ?? Convert.FromBase64String(factory.SigningKey)),
                    SecurityAlgorithms.HmacSha256)
                : null
        };

        return Handler.CreateToken(descriptor);
    }

    [Fact]
    public async Task Genuine_token_is_accepted()
    {
        var token = await GenuineTokenAsync();

        var response = await _client.GetWithTokenAsync(MeUrl, token.EncodedToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Re_signed_token_with_the_correct_key_is_accepted_which_validates_the_forging_helper()
    {
        var response = await _client.GetWithTokenAsync(MeUrl, Forge(await GenuineTokenAsync()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Missing_token_is_rejected_with_problem_details()
    {
        var response = await _client.GetWithTokenAsync(MeUrl, accessToken: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_signature_is_rejected()
    {
        var forged = Forge(await GenuineTokenAsync(), key: RandomNumberGenerator.GetBytes(48));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Unsigned_token_is_rejected()
    {
        var forged = Forge(await GenuineTokenAsync(), sign: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var forged = Forge(
            await GenuineTokenAsync(),
            issuedAt: DateTime.UtcNow.AddHours(-1),
            expires: DateTime.UtcNow.AddMinutes(-5));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Wrong_issuer_is_rejected()
    {
        var forged = Forge(await GenuineTokenAsync(), issuer: "https://evil.example");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Wrong_audience_is_rejected()
    {
        var forged = Forge(await GenuineTokenAsync(), audience: "some-other-api");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Token_for_another_user_id_is_rejected_because_the_stamp_does_not_match()
    {
        var victim = await factory.CreateUserAsync(RoleNames.Admin);
        var forged = Forge(await GenuineTokenAsync(), subject: victim.Id.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task Garbage_token_is_rejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetWithTokenAsync(MeUrl, "not.a.jwt")).StatusCode);
    }
}
