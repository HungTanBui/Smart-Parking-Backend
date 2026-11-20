using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for PaymentReceipt.
/// </summary>
public class PaymentReceiptConfiguration : IEntityTypeConfiguration<PaymentReceipt>
{
    public void Configure(EntityTypeBuilder<PaymentReceipt> builder)
    {
        builder.ToTable("PaymentReceipts");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReceiptNumber)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(x => x.ReceiptNumber)
            .IsUnique();

        builder.Property(x => x.PaymentId)
            .IsRequired();

        builder.HasIndex(x => x.PaymentId);

        builder.Property(x => x.OrderReferenceId)
            .HasMaxLength(100);

        builder.Property(x => x.UserId);

        builder.Property(x => x.PayerName)
            .HasMaxLength(200);

        builder.Property(x => x.LicensePlate)
            .HasMaxLength(20);

        builder.Property(x => x.PreTaxAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.VatRate)
            .HasPrecision(5, 4)
            .IsRequired();

        builder.Property(x => x.VatAmount)
            .HasPrecision(18, 2)
            .IsRequired();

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
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.IssuedAtUtc)
            .IsRequired();

        builder.Property(x => x.ParkingLotName)
            .HasMaxLength(200);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.HasOne(x => x.PaymentTransaction)
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

