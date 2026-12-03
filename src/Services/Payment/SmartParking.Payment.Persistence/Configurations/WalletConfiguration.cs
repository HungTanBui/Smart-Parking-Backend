using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for Wallet entity.
/// </summary>
public class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    /// <summary>Configures the Wallet table and its indexes.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("Wallets");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.HasIndex(x => x.UserId)
            .IsUnique();

        builder.Property(x => x.Balance)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Currency)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.PinHash)
            .HasMaxLength(256)
            .IsRequired(false);

        builder.Property(x => x.FailedPinAttempts)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.LowBalanceAlertThreshold)
            .HasPrecision(18, 2)
            .HasDefaultValue(50000m)
            .IsRequired();

        builder.Property(x => x.PinFreePaymentLimit)
            .HasPrecision(18, 2)
            .HasDefaultValue(1000000m)
            .IsRequired();

        builder.Property(x => x.DailySpendingLimit)
            .HasPrecision(18, 2)
            .HasDefaultValue(5000000m)
            .IsRequired();

        builder.Property(x => x.LoyaltyPoints)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.LifetimeLoyaltyPoints)
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.HasMany(x => x.Transactions)
            .WithOne(x => x.Wallet)
            .HasForeignKey(x => x.WalletId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

