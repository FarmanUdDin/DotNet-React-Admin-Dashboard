namespace AdminFlow.Infrastructure.Persistence.Seed;

/// <summary>
/// Initial administrator account, bound from the <c>AdminSeed</c> configuration section.
/// </summary>
/// <remarks>
/// Supply <see cref="Email"/> and <see cref="Password"/> through .NET user secrets or
/// environment variables (<c>AdminSeed__Email</c>, <c>AdminSeed__Password</c>); never
/// commit them to source control.
/// </remarks>
public sealed class AdminSeedOptions
{
    public const string SectionName = "AdminSeed";

    public string? Email { get; set; }

    public string? Password { get; set; }

    public string FirstName { get; set; } = "System";

    public string LastName { get; set; } = "Administrator";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(Password);
}
