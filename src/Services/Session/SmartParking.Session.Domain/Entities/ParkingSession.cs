using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Domain.Entities;

public class ParkingSession
{
    public Guid Id { get; private set; }
    public string SessionCode { get; private set; } = string.Empty;
    public Guid ParkingLotId { get; private set; }
    public Guid SlotId { get; private set; }
    public string SlotCode { get; private set; } = string.Empty;
    public string? RegisteredVehicleId { get; private set; }
    public Guid? OwnerUserId { get; private set; }

    public ParkingSessionStatus Status { get; private set; } = ParkingSessionStatus.Active;
    public string VehicleType { get; private set; } = "Car";
    public string? BodyType { get; private set; }

    // Entry Lane Data
    public string EntryLicensePlate { get; private set; } = string.Empty;
    public string NormalizedEntryPlate { get; private set; } = string.Empty;
    public DateTime EntryTimeUtc { get; private set; }
    public string EntryFullImagePath { get; private set; } = string.Empty;
    public string? EntryCroppedPlatePath { get; private set; }
    public double EntryConfidence { get; private set; }
    public bool EntryAutoAccepted { get; private set; }
    public Guid? CheckInStaffId { get; private set; }
    public string? CheckInStaffName { get; private set; }

    // Exit Lane Data
    public string? ExitLicensePlate { get; private set; }
    public string? NormalizedExitPlate { get; private set; }
    public DateTime? ExitTimeUtc { get; private set; }
    public string? ExitFullImagePath { get; private set; }
    public string? ExitCroppedPlatePath { get; private set; }
    public double? ExitConfidence { get; private set; }
    public bool? IsPlateMatched { get; private set; }
    public Guid? CheckOutStaffId { get; private set; }
    public string? CheckOutStaffName { get; private set; }

    // Locked Tariff Snapshot (BR-PAY-05) & Fee
    public int GraceMinutes { get; private set; } = 15;
    public int RoundingMinutes { get; private set; } = 15;
    public int FirstBlockMinutes { get; private set; } = 90;
    public long FirstBlockPriceVnd { get; private set; } = 30_000;
    public long HourlyPriceVnd { get; private set; } = 10_000;
    public long OvernightFeeVnd { get; private set; } = 50_000;
    public int ExtendedBlockMinutes { get; private set; } = 720;
    public long ExtendedBlockPriceVnd { get; private set; } = 75_000;
    public string OvernightStart { get; private set; } = "22:00";
    public string OvernightEnd { get; private set; } = "06:00";
    public decimal DynamicMultiplier { get; private set; } = 1.0m;

    public int? TotalDurationMinutes { get; private set; }
    public long TotalFeeVnd { get; private set; }
    public string? Notes { get; private set; }

    // Booking this stay was prepaid under; unique when set, so one booking opens at most one session.
    public Guid? ReservationId { get; private set; }

    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private ParkingSession() { }

    public static ParkingSession CreateCheckIn(
        Guid id,
        Guid parkingLotId,
        Guid slotId,
        string slotCode,
        string entryLicensePlate,
        string entryFullImagePath,
        string? entryCroppedPlatePath,
        double entryConfidence,
        bool entryAutoAccepted,
        SessionPricingSnapshot pricing,
        string vehicleType = "Car",
        string? bodyType = null,
        string? registeredVehicleId = null,
        Guid? ownerUserId = null,
        Guid? checkInStaffId = null,
        string? checkInStaffName = null,
        DateTime? entryTimeUtc = null,
        Guid? reservationId = null)
    {
        var formattedPlate = LicensePlateNormalizer.FormatDisplay(entryLicensePlate);
        var normalizedPlate = LicensePlateNormalizer.Normalize(entryLicensePlate);
        if (string.IsNullOrWhiteSpace(normalizedPlate))
        {
            throw new ArgumentException("Biển số xe vào không được để trống.", nameof(entryLicensePlate));
        }

        var nowUtc = entryTimeUtc ?? DateTime.UtcNow;
        var shortSuffix = id.ToString("N")[..6].ToUpperInvariant();

        return new ParkingSession
        {
            Id = id,
            SessionCode = $"SES-{nowUtc:yyyyMMdd}-{shortSuffix}",
            ParkingLotId = parkingLotId,
            SlotId = slotId,
            SlotCode = slotCode.Trim().ToUpperInvariant(),
            RegisteredVehicleId = registeredVehicleId,
            OwnerUserId = ownerUserId,
            Status = ParkingSessionStatus.Active,
            VehicleType = string.IsNullOrWhiteSpace(vehicleType) ? "Car" : vehicleType.Trim(),
            BodyType = bodyType?.Trim(),
            EntryLicensePlate = formattedPlate,
            NormalizedEntryPlate = normalizedPlate,
            EntryTimeUtc = nowUtc,
            EntryFullImagePath = entryFullImagePath,
            EntryCroppedPlatePath = entryCroppedPlatePath,
            EntryConfidence = Math.Clamp(entryConfidence, 0, 100),
            EntryAutoAccepted = entryAutoAccepted,
            CheckInStaffId = checkInStaffId,
            CheckInStaffName = checkInStaffName?.Trim(),
            GraceMinutes = pricing.GraceMinutes,
            RoundingMinutes = pricing.RoundingMinutes,
            FirstBlockMinutes = pricing.FirstBlockMinutes,
            FirstBlockPriceVnd = pricing.FirstBlockPriceVnd,
            HourlyPriceVnd = pricing.HourlyPriceVnd,
            OvernightFeeVnd = pricing.OvernightFeeVnd,
            ExtendedBlockMinutes = pricing.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd = pricing.ExtendedBlockPriceVnd,
            OvernightStart = pricing.OvernightStart,
            OvernightEnd = pricing.OvernightEnd,
            DynamicMultiplier = pricing.DynamicMultiplier,
            TotalFeeVnd = 0,
            ReservationId = reservationId == Guid.Empty ? null : reservationId
        };
    }

    public SessionPricingSnapshot GetPricingSnapshot() =>
        new(GraceMinutes, RoundingMinutes, FirstBlockMinutes, FirstBlockPriceVnd, HourlyPriceVnd, OvernightFeeVnd,
            ExtendedBlockMinutes, ExtendedBlockPriceVnd, OvernightStart, OvernightEnd, DynamicMultiplier);

    public (int TotalMinutes, long FeeVnd, string FormattedDuration) EstimateFeeAt(DateTime checkOutTimeUtc) =>
        SessionFeeCalculator.Calculate(EntryTimeUtc, checkOutTimeUtc, GetPricingSnapshot());

    /// <summary>Links an overlapping booking to a walk-in stay for prepaid credit.</summary>
    /// <param name="reservationId">Reservation to link.</param>
    public void LinkReservation(Guid reservationId)
    {
        if (ReservationId == null && reservationId != Guid.Empty)
        {
            ReservationId = reservationId;
        }
    }

    public void CompleteCheckOut(
        string exitLicensePlate,
        string? exitFullImagePath,
        string? exitCroppedPlatePath,
        double exitConfidence,
        Guid? checkOutStaffId = null,
        string? checkOutStaffName = null,
        DateTime? exitTimeUtc = null,
        long? overriddenFeeVnd = null,
        string? notes = null)
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Phiên đỗ xe này đã kết thúc hoặc đã bị hủy.");
        }

        var formattedExitPlate = LicensePlateNormalizer.FormatDisplay(exitLicensePlate);
        var normalizedExit = LicensePlateNormalizer.Normalize(exitLicensePlate);
        if (string.IsNullOrWhiteSpace(normalizedExit))
        {
            throw new ArgumentException("Biển số xe ra không được để trống.", nameof(exitLicensePlate));
        }

        var completedAtUtc = exitTimeUtc ?? DateTime.UtcNow;
        if (completedAtUtc < EntryTimeUtc)
        {
            completedAtUtc = DateTime.UtcNow;
        }

        var (totalMinutes, calculatedFeeVnd, _) = EstimateFeeAt(completedAtUtc);

        ExitLicensePlate = formattedExitPlate;
        NormalizedExitPlate = normalizedExit;
        ExitTimeUtc = completedAtUtc;
        ExitFullImagePath = exitFullImagePath;
        ExitCroppedPlatePath = exitCroppedPlatePath;
        ExitConfidence = Math.Clamp(exitConfidence, 0, 100);
        IsPlateMatched = string.Equals(NormalizedEntryPlate, normalizedExit, StringComparison.OrdinalIgnoreCase);
        CheckOutStaffId = checkOutStaffId;
        CheckOutStaffName = checkOutStaffName?.Trim();
        TotalDurationMinutes = totalMinutes;
        TotalFeeVnd = overriddenFeeVnd.HasValue && overriddenFeeVnd.Value >= 0 ? overriddenFeeVnd.Value : calculatedFeeVnd;
        Notes = notes?.Trim();
        Status = ParkingSessionStatus.Completed;
    }
}
