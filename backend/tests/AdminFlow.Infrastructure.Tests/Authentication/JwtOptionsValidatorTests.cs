using System.Security.Cryptography;
using AdminFlow.Infrastructure.Authentication;

namespace AdminFlow.Infrastructure.Tests.Authentication;

public sealed class JwtOptionsValidatorTests
{
    private static JwtOptions Valid() => new()
    {
        Issuer = "issuer",
        Audience = "audience",
        SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        AccessTokenExpirationMinutes = 15
    };

    private static bool IsValid(JwtOptions options) => new JwtOptionsValidator().Validate(null, options).Succeeded;

    [Fact]
    public void A_256_bit_base64_key_with_issuer_and_audience_is_valid() => Assert.True(IsValid(Valid()));

    [Fact]
    public void Missing_signing_key_fails_with_setup_instructions()
    {
        var options = Valid();
        options.SigningKey = "";

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("user-secrets", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Keys_shorter_than_256_bits_are_rejected()
    {
        var options = Valid();
        options.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(31));

        Assert.False(IsValid(options));
    }

    [Fact]
    public void Non_base64_keys_are_rejected()
    {
        var options = Valid();
        options.SigningKey = "this is a passphrase, not a base64 key!!";

        Assert.False(IsValid(options));
    }

    [Theory]
    [InlineData("", "aud")]
    [InlineData("iss", " ")]
    public void Issuer_and_audience_are_required(string issuer, string audience)
    {
        var options = Valid();
        options.Issuer = issuer;
        options.Audience = audience;

        Assert.False(IsValid(options));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void Access_token_lifetime_must_be_short(int minutes)
    {
        var options = Valid();
        options.AccessTokenExpirationMinutes = minutes;

        Assert.False(IsValid(options));
    }
}
