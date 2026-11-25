using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="LoyaltyTransaction"/>.
/// </summary>
public class LoyaltyTransactionConfiguration : IEntityTypeConfiguration<LoyaltyTransaction>
{
    /// <summary>
    /// Configures the LoyaltyTransaction entity mapping.
    /// </summary>
    /// <param name="builder">Entity type builder.</param>
    public void Configure(EntityTypeBuilder<LoyaltyTransaction> builder)
    {
        builder.ToTable("LoyaltyTransactions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.WalletId).IsRequired();
        builder.Property(x => x.UserId).IsRequired();

        builder.Property(x => x.TransactionType)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.PointsDelta).IsRequired();
        builder.Property(x => x.BalanceAfter).IsRequired();
        builder.Property(x => x.LifetimeBalanceAfter).IsRequired();

        builder.Property(x => x.AmountVnd)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.ReferenceId)
            .HasMaxLength(100);

        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne(x => x.Wallet)
            .WithMany()
            .HasForeignKey(x => x.WalletId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.CreatedAt })
            .HasDatabaseName("IX_LoyaltyTransactions_UserId_CreatedAt");

        builder.HasIndex(x => new { x.ReferenceId, x.TransactionType })
            .HasDatabaseName("IX_LoyaltyTransactions_ReferenceId_Type");
    }
}
