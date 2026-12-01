using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for PaymentTransaction.
/// </summary>
public class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    /// <summary>
    /// Configures the entity of type PaymentTransaction.
    /// </summary>
    /// <param name="builder">The builder to be used to configure the entity type.</param>
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions");

        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.CreatedAt, x.Id })
            .HasFilter("[Status] = 'Pending'");

        builder.Property(x => x.TransactionReference)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(x => x.TransactionReference)
            .IsUnique();

        builder.Property(x => x.OrderReferenceId)
            .HasMaxLength(100);

        builder.HasIndex(x => x.OrderReferenceId);

        // Cash only: historic Vnpay/Wallet duplicates may exist, so the guard must not cover them. Completed and
        // Success are one enum value (2) and EF may write either name.
        builder.HasIndex(x => new { x.OrderReferenceId, x.PaymentType })
            .IsUnique()
            .HasFilter("[PaymentMethod] = 'Cash' AND [Status] IN ('Completed', 'Success') AND [OrderReferenceId] IS NOT NULL")
            .HasDatabaseName("UX_PaymentTransactions_Cash_Order_Type");

        builder.HasIndex(x => x.UserId);

        // Serves the per-lot list of pending cash refunds.
        builder.HasIndex(x => new { x.LotId, x.PaymentType, x.Status });

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.PaymentMethod)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.PaymentType)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.OrderInfo)
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.VnpayTransactionNo)
            .HasMaxLength(100);

        builder.Property(x => x.BankCode)
            .HasMaxLength(50);

        builder.Property(x => x.BankTranNo)
            .HasMaxLength(100);

        builder.Property(x => x.CardType)
            .HasMaxLength(50);

        builder.Property(x => x.VnpayResponseCode)
            .HasMaxLength(10);

        builder.Property(x => x.FailureReason)
            .HasMaxLength(500);

        builder.Property(x => x.RetryCount)
            .HasDefaultValue(0);

        builder.Property(x => x.LastRetryAtUtc);

        builder.Property(x => x.ExpiredAtUtc);

        builder.Property(x => x.NeedsBookingReconciliation)
            .HasDefaultValue(false);

        builder.HasIndex(x => x.NeedsBookingReconciliation)
            .HasFilter("[NeedsBookingReconciliation] = 1")
            .HasDatabaseName("IX_PaymentTransactions_NeedsBookingReconciliation");

        builder.Property(x => x.CreatedAt)
            .IsRequired();
    }
}
