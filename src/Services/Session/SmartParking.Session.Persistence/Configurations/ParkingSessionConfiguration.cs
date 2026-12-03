using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Configurations;

/// <summary>Maps ParkingSession storage and indexes.</summary>
public class ParkingSessionConfiguration : IEntityTypeConfiguration<ParkingSession>
{
    /// <summary>Configures session persistence and active occupancy constraints.</summary>
    /// <param name="builder">Entity mapping builder.</param>
    public void Configure(EntityTypeBuilder<ParkingSession> builder)
    {
        builder.ToTable("ParkingSessions");

        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.OwnerUserId, x.Status, x.EntryTimeUtc });
        builder.HasIndex(x => new { x.Status, x.ExitTimeUtc, x.Id });

        builder.Property(x => x.SessionCode)
            .HasMaxLength(32)
            .IsRequired();

        builder.HasIndex(x => x.SessionCode)
            .IsUnique();

        builder.Property(x => x.ParkingLotId)
            .IsRequired();

        builder.Property(x => x.SlotId)
            .IsRequired();

        builder.Property(x => x.SlotCode)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.RegisteredVehicleId)
            .HasMaxLength(64);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(x => x.VehicleType)
            .HasMaxLength(24)
            .IsRequired();

        builder.Property(x => x.BodyType)
            .HasMaxLength(32);

        builder.Property(x => x.EntryLicensePlate)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.NormalizedEntryPlate)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.EntryTimeUtc)
            .IsRequired();

        builder.Property(x => x.EntryFullImagePath)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.EntryCroppedPlatePath)
            .HasMaxLength(500);

        builder.Property(x => x.ExitLicensePlate)
            .HasMaxLength(20);

        builder.Property(x => x.NormalizedExitPlate)
            .HasMaxLength(20);

        builder.Property(x => x.ExitFullImagePath)
            .HasMaxLength(500);

        builder.Property(x => x.ExitCroppedPlatePath)
            .HasMaxLength(500);

        builder.Property(x => x.CheckInStaffName)
            .HasMaxLength(100);

        builder.Property(x => x.CheckOutStaffName)
            .HasMaxLength(100);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.Property(x => x.OvernightStart)
            .HasMaxLength(5)
            .HasDefaultValue("22:00")
            .IsRequired();

        builder.Property(x => x.OvernightEnd)
            .HasMaxLength(5)
            .HasDefaultValue("06:00")
            .IsRequired();

        builder.Property(x => x.ExtendedBlockMinutes)
            .HasDefaultValue(720)
            .IsRequired();

        // A lot may set this price to 0 (free). With a database default, EF treats 0 as "not set" and the column
        // would silently become 75 000 on insert, so only -1 is the "not set" value.
        builder.Property(x => x.ExtendedBlockPriceVnd)
            .HasDefaultValue(75000L)
            .HasSentinel(-1L)
            .IsRequired();

        // Sessions created before dynamic pricing keep the normal price
        builder.Property(x => x.DynamicMultiplier)
            .HasPrecision(3, 2)
            .HasDefaultValue(1.0m)
            .IsRequired();

        // NULL marks a session from before time-segmented peak pricing (billed by DynamicMultiplier), so no default
        builder.Property(x => x.PeakWindowsJson)
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);


        builder.Property(x => x.PeakSurchargeVnd)
            .IsRequired(false);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.Property(x => x.FeePendingReconciliation).IsRequired();
        builder.Property(x => x.FeeReconciledAtUtc);
        builder.Property(x => x.CheckoutPaymentStatus).HasMaxLength(16);
        builder.Ignore(x => x.IsVehicleAutoPaymentCandidate);
        builder.Property(x => x.SlotReleased).IsRequired();
        builder.Property(x => x.BookingCompleted).IsRequired();
        builder.Property(x => x.BookedEndTimeUtc).IsRequired(false);
        builder.Property(x => x.WrongSlotReportedAtUtc).IsRequired(false);

        // BR-SPOT-05: A vehicle can have only one open parking session at a time
        builder.HasIndex(x => x.NormalizedEntryPlate)
            .HasDatabaseName("IX_ParkingSessions_Active_NormalizedEntryPlate")
            .HasFilter("[Status] = 'Active'")
            .IsUnique();

        // One booking can open at most one session; walk-in sessions have no ReservationId.
        builder.HasIndex(x => x.ReservationId)
            .HasDatabaseName("IX_ParkingSessions_ReservationId")
            .HasFilter("[ReservationId] IS NOT NULL")
            .IsUnique();

        builder.HasIndex(x => new { x.ParkingLotId, x.Status })
            .HasDatabaseName("IX_ParkingSessions_ParkingLotId_Status");

        builder.HasIndex(x => new { x.SlotCode, x.Status })
            .HasDatabaseName("IX_ParkingSessions_SlotCode_Status");

        builder.HasIndex(x => new { x.ParkingLotId, x.SlotCode })
            .HasDatabaseName("IX_ParkingSessions_Active_Lot_Slot")
            .HasFilter("[Status] = 'Active' AND [SlotCode] <> ''")
            .IsUnique();

        builder.HasIndex(x => new { x.Status, x.BookedEndTimeUtc })
            .HasDatabaseName("IX_ParkingSessions_Status_BookedEndTimeUtc");
    }
}
