using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="VatInvoice"/>.
/// </summary>
public class VatInvoiceConfiguration : IEntityTypeConfiguration<VatInvoice>
{
    /// <summary>
    /// Configures database table schema, indexes, and nullable corporate/individual buyer fields.
    /// </summary>
    /// <param name="builder">Entity type builder.</param>
    public void Configure(EntityTypeBuilder<VatInvoice> builder)
    {
        builder.ToTable("VatInvoices");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvoiceNumber)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(x => x.InvoiceNumber)
            .IsUnique();

        builder.Property(x => x.InvoiceSerial)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.InvoiceType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(InvoiceType.Corporate)
            .HasSentinel((InvoiceType)0)
            .IsRequired();

        builder.Property(x => x.PaymentId)
            .IsRequired();

        builder.HasIndex(x => x.PaymentId)
            .IsUnique();

        builder.Property(x => x.ReceiptId);

        builder.Property(x => x.UserId);

        builder.Property(x => x.BuyerCompanyName)
            .HasMaxLength(255);

        builder.Property(x => x.BuyerTaxCode)
            .HasMaxLength(20);

        builder.Property(x => x.BuyerAddress)
            .HasMaxLength(500);

        builder.Property(x => x.BuyerEmail)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(x => x.BuyerName)
            .HasMaxLength(200);

        builder.Property(x => x.BuyerPhone)
            .HasMaxLength(20);

        builder.Property(x => x.BuyerCitizenId)
            .HasMaxLength(20);

        builder.Property(x => x.SellerName)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(x => x.SellerTaxCode)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.SellerAddress)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.SellerPhone)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(x => x.PreTaxAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.VatRate)
            .HasPrecision(5, 4)
            .IsRequired();

        builder.Property(x => x.VatAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.TotalAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.AmountInWords)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.IssuedAtUtc)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasOne(x => x.PaymentTransaction)
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PaymentReceipt)
            .WithMany()
            .HasForeignKey(x => x.ReceiptId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
