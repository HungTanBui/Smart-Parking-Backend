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

        builder.Property(x => x.TransactionReference)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(x => x.TransactionReference)
            .IsUnique();

        builder.Property(x => x.OrderReferenceId)
            .HasMaxLength(100);

        builder.HasIndex(x => x.OrderReferenceId);

        builder.HasIndex(x => x.UserId);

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

        builder.Property(x => x.CreatedAt)
            .IsRequired();
    }
}
