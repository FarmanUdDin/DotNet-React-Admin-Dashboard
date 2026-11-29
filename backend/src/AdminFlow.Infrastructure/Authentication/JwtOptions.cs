using Microsoft.Extensions.Options;

namespace AdminFlow.Infrastructure.Authentication;

/// <summary>
/// JWT access-token settings, bound from the <c>Jwt</c> configuration section and
/// validated at startup.
/// </summary>
/// <remarks>
/// <see cref="SigningKey"/> is a secret. Supply it with .NET user secrets in development
/// and an environment variable (<c>Jwt__SigningKey</c>) or secret store in production.
/// It must never be committed.
/// </remarks>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>256 bits: the minimum key size for HMAC-SHA256.</summary>
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    /// <summary>Base64-encoded random key of at least <see cref="MinimumSigningKeyBytes"/> bytes.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenExpirationMinutes { get; set; } = 15;

    /// <summary>Tolerance for clock differences between servers when checking token lifetimes.</summary>
    public int ClockSkewSeconds { get; set; } = 30;

    /// <summary>Decodes <see cref="SigningKey"/>. Call only after options validation has succeeded.</summary>
    public byte[] GetSigningKeyBytes() => Convert.FromBase64String(SigningKey);
}

internal sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add(
                "Jwt:SigningKey is not configured. For local development, set a random Base64 key with " +
                "'dotnet user-secrets set \"Jwt:SigningKey\" <key> --project src/AdminFlow.API' " +
                "(see docs/authentication-and-authorization.md). In production, use the Jwt__SigningKey environment variable or a secret store.");
        }
        else
        {
            var buffer = new byte[options.SigningKey.Length];
            if (!Convert.TryFromBase64String(options.SigningKey, buffer, out var length))
            {
                failures.Add("Jwt:SigningKey must be Base64-encoded.");
            }
            else if (length < JwtOptions.MinimumSigningKeyBytes)
            {
                failures.Add(
                    $"Jwt:SigningKey must decode to at least {JwtOptions.MinimumSigningKeyBytes} bytes (256 bits); it decodes to {length}.");
            }
        }

        if (options.AccessTokenExpirationMinutes is < 1 or > 60)
        {
            failures.Add("Jwt:AccessTokenExpirationMinutes must be between 1 and 60.");
        }

        if (options.ClockSkewSeconds is < 0 or > 300)
        {
            failures.Add("Jwt:ClockSkewSeconds must be between 0 and 300.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
