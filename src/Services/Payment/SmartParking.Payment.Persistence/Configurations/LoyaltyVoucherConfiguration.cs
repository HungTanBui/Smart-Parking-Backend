using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="LoyaltyVoucher"/>.
/// </summary>
public class LoyaltyVoucherConfiguration : IEntityTypeConfiguration<LoyaltyVoucher>
{
    /// <summary>
    /// Configures the LoyaltyVoucher entity mapping.
    /// </summary>
    /// <param name="builder">Entity type builder.</param>
    public void Configure(EntityTypeBuilder<LoyaltyVoucher> builder)
    {
        builder.ToTable("LoyaltyVouchers");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.WalletId).IsRequired();
        builder.Property(x => x.UserId).IsRequired();

        builder.Property(x => x.Code)
            .IsRequired()
            .HasMaxLength(40);

        builder.Property(x => x.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.DiscountAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.MinOrderAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.PointsCost).IsRequired();

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>()
            .IsConcurrencyToken();

        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.UsedAt);
        builder.Property(x => x.UsedReferenceId).HasMaxLength(100);
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne(x => x.Wallet)
            .WithMany()
            .HasForeignKey(x => x.WalletId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.Code)
            .IsUnique()
            .HasDatabaseName("UX_LoyaltyVouchers_Code");

        builder.HasIndex(x => new { x.UserId, x.CreatedAt })
            .HasDatabaseName("IX_LoyaltyVouchers_UserId_CreatedAt");
    }
}
