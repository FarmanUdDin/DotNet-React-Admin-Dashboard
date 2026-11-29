using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AdminFlow.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    /// <summary>
    /// Large enough for a Base64 or hex encoded SHA-256/SHA-512 digest.
    /// </summary>
    private const int TokenHashMaxLength = 128;

    /// <summary>Maximum textual length of an IPv6 address (with IPv4 tail).</summary>
    private const int IpAddressMaxLength = 45;

    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.TokenHash).HasMaxLength(TokenHashMaxLength).IsRequired();
        builder.Property(t => t.ReplacedByTokenHash).HasMaxLength(TokenHashMaxLength);
        builder.Property(t => t.CreatedByIp).HasMaxLength(IpAddressMaxLength);
        builder.Property(t => t.RevokedByIp).HasMaxLength(IpAddressMaxLength);

        builder.Property(t => t.RevocationReason)
            .HasConversion<string>()
            .HasMaxLength(32);

        // Optimistic concurrency: revoking issues "UPDATE ... WHERE Id = @id AND RevokedAt IS NULL",
        // so when two requests try to rotate the same token concurrently, only one can succeed.
        builder.Property(t => t.RevokedAt).IsConcurrencyToken();

        builder.Ignore(t => t.IsRevoked);

        // Token lookup during refresh is by hash; hashes are unique per token.
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => new { t.UserId, t.ExpiresAt });
        builder.HasIndex(t => t.FamilyId);

        // Tokens are credentials, not business history: they are removed with their user.
        builder.HasOne<ApplicationUser>()
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
