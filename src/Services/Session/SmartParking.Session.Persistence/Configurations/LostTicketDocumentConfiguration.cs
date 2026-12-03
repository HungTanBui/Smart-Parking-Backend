using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Configurations;

/// <summary>Configures lost-ticket document persistence.</summary>
public sealed class LostTicketDocumentConfiguration : IEntityTypeConfiguration<LostTicketDocument>
{
    /// <summary>Configures document columns and lookup indexes.</summary>
    /// <param name="builder">Entity mapping builder.</param>
    public void Configure(EntityTypeBuilder<LostTicketDocument> builder)
    {
        builder.ToTable("LostTicketDocuments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ObjectPath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.KeyId).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => new { x.SessionId, x.DeletedAtUtc });
        builder.HasIndex(x => new { x.ExpiresAtUtc, x.DeletedAtUtc });

        builder.HasOne<ParkingSession>()
            .WithMany()
            .HasForeignKey(x => x.SessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
