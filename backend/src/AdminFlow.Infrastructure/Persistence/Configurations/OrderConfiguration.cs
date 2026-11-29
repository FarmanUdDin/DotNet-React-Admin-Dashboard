using AdminFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AdminFlow.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders", table =>
        {
            table.HasCheckConstraint("CK_Orders_Subtotal_NonNegative", "[Subtotal] >= 0");
            table.HasCheckConstraint("CK_Orders_Tax_NonNegative", "[Tax] >= 0");
            table.HasCheckConstraint("CK_Orders_TotalAmount_NonNegative", "[TotalAmount] >= 0");
        });

        builder.HasKey(o => o.Id);

        builder.Property(o => o.OrderNumber).HasMaxLength(32).IsRequired();
        builder.Property(o => o.OrderDate).IsRequired();
        builder.Property(o => o.Notes).HasMaxLength(1000);

        // Stored as text so the database stays readable and enum reordering is safe.
        // Also an optimistic-concurrency token: status updates run as
        // "UPDATE ... WHERE Id = @id AND Status = @current", so two concurrent transitions
        // (for example, two cancellations) cannot both succeed.
        builder.Property(o => o.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsConcurrencyToken();

        builder.Property(o => o.Subtotal).HasPrecision(18, 2);
        builder.Property(o => o.Tax).HasPrecision(18, 2);
        builder.Property(o => o.TotalAmount).HasPrecision(18, 2);

        builder.HasIndex(o => o.OrderNumber).IsUnique();

        // Recent orders and date filters.
        builder.HasIndex(o => o.OrderDate);

        // Dashboard revenue queries filter by status and date range and sum TotalAmount; the
        // included column makes them index-only. Status is the leading column, so this also
        // serves status filters (replacing the former single-column Status index).
        builder.HasIndex(o => new { o.Status, o.OrderDate })
            .HasDatabaseName("IX_Orders_Status_OrderDate")
            .IncludeProperties(o => o.TotalAmount);

        // Orders are historical records: a customer with orders cannot be deleted.
        builder.HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        // Items are part of the order aggregate and are removed with it.
        builder.HasMany(o => o.Items)
            .WithOne(i => i.Order)
            .HasForeignKey(i => i.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
