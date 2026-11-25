using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for InvoiceAuditLog.
/// </summary>
public class InvoiceAuditLogConfiguration : IEntityTypeConfiguration<InvoiceAuditLog>
{
    public void Configure(EntityTypeBuilder<InvoiceAuditLog> builder)
    {
        builder.ToTable("InvoiceAuditLogs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Action)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.InvoiceId);

        builder.HasIndex(x => x.InvoiceId);

        builder.Property(x => x.PaymentId)
            .IsRequired();

        builder.HasIndex(x => x.PaymentId);

        builder.Property(x => x.ActorId)
            .HasMaxLength(100);

        builder.Property(x => x.ActorEmail)
            .HasMaxLength(255);

        builder.Property(x => x.IpAddress)
            .HasMaxLength(50);

        builder.Property(x => x.UserAgent)
            .HasMaxLength(500);

        builder.Property(x => x.Details)
            .HasMaxLength(2000);

        builder.Property(x => x.TimestampUtc)
            .IsRequired();

        builder.HasIndex(x => x.TimestampUtc);
    }
}

