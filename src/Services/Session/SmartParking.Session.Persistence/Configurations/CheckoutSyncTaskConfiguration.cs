using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Configurations;

/// <summary>
/// Entity Framework configuration for <see cref="CheckoutSyncTask"/> outbox records.
/// </summary>
public class CheckoutSyncTaskConfiguration : IEntityTypeConfiguration<CheckoutSyncTask>
{
    /// <summary>
    /// Configures the <c>CheckoutSyncTasks</c> table schema and pending retry indexes.
    /// </summary>
    /// <param name="builder">Entity mapping builder.</param>
    public void Configure(EntityTypeBuilder<CheckoutSyncTask> builder)
    {
        builder.ToTable("CheckoutSyncTasks");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SessionId).IsRequired();
        builder.Property(x => x.ParkingLotId).IsRequired();
        builder.Property(x => x.SlotId).IsRequired();

        builder.Property(x => x.SlotCode)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.EntryLicensePlate)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.ReservationId);

        builder.Property(x => x.NeedsFeeReconciliation).IsRequired();
        builder.Property(x => x.FeeReconciled).IsRequired();
        builder.Property(x => x.NeedsSlotRelease).IsRequired();
        builder.Property(x => x.SlotReleased).IsRequired();
        builder.Property(x => x.NeedsBookingCompletion).IsRequired();
        builder.Property(x => x.BookingCompleted).IsRequired();
        builder.Property(x => x.NeedsPaymentRecording).IsRequired();
        builder.Property(x => x.PaymentRecorded).IsRequired();
        builder.Property(x => x.RetryCount).IsRequired();
        builder.Property(x => x.NextRetryAtUtc).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CompletedAtUtc);

        builder.Ignore(x => x.IsFullySynced);

        builder.HasOne<ParkingSession>()
            .WithMany()
            .HasForeignKey(x => x.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.SessionId)
            .HasDatabaseName("IX_CheckoutSyncTasks_SessionId")
            .IsUnique();

        builder.HasIndex(x => x.NextRetryAtUtc)
            .HasDatabaseName("IX_CheckoutSyncTasks_Pending_NextRetryAtUtc")
            .HasFilter("[CompletedAtUtc] IS NULL");
    }
}
