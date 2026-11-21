using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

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

    /// <summary>
    /// Peak schedule captured at entry (<see cref="PeakWindowJson"/> form). NULL = session from before time-segmented
    /// peak pricing or an older Parking: billed with <see cref="DynamicMultiplier"/> on the whole stay. "[]" = no peak window.
    /// </summary>
    public string? PeakWindowsJson { get; private set; }

    /// <summary>Nearly-full multiplier captured at entry (1.00 for a booked slot); NULL when <see cref="PeakWindowsJson"/> is NULL.</summary>
    public decimal? OccupancyMultiplier { get; private set; }

    /// <summary>
    /// Peak surcharge of the computed time fee of the whole stay, recorded at exit for display and reconciliation; it is
    /// already inside the computed fee, never added to <see cref="TotalFeeVnd"/>. NULL while the session is open.
    /// </summary>
    public long? PeakSurchargeVnd { get; private set; }

    public int? TotalDurationMinutes { get; private set; }
    public long TotalFeeVnd { get; private set; }
    public string? Notes { get; private set; }

    // Booking this stay was prepaid under; unique when set, so one booking opens at most one session.
    public Guid? ReservationId { get; private set; }

    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private ParkingSession() { }

    /// <summary>
    /// Opens a session at check-in with the tariff, dynamic pricing and peak schedule locked at entry (BR-PAY-05).
    /// </summary>
    /// <param name="id">Session id.</param>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="slotId">Slot occupied.</param>
    /// <param name="slotCode">Slot code.</param>
    /// <param name="entryLicensePlate">Plate read at entry.</param>
    /// <param name="entryFullImagePath">Entry image path.</param>
    /// <param name="entryCroppedPlatePath">Cropped plate image path, if any.</param>
    /// <param name="entryConfidence">Plate recognition confidence (0-100).</param>
    /// <param name="entryAutoAccepted">Whether the plate was accepted without staff.</param>
    /// <param name="pricing">Pricing snapshot from Parking; its peak schedule NULL keeps the old whole-stay rule.</param>
    /// <param name="vehicleType">Vehicle type.</param>
    /// <param name="bodyType">Body type, if known.</param>
    /// <param name="registeredVehicleId">Registered vehicle, if any.</param>
    /// <param name="ownerUserId">Owner, if known.</param>
    /// <param name="checkInStaffId">Staff who checked in, null for the automatic gate.</param>
    /// <param name="checkInStaffName">Staff name.</param>
    /// <param name="entryTimeUtc">Entry time; now when null.</param>
    /// <param name="reservationId">Booking the stay is prepaid under, if any.</param>
    /// <returns>The active session.</returns>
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
            PeakWindowsJson = pricing.PeakWindows is null ? null : PeakWindowJson.Serialize(pricing.PeakWindows),
            OccupancyMultiplier = pricing.PeakWindows is null ? null : pricing.OccupancyMultiplier ?? 1.0m,
            TotalFeeVnd = 0,
            ReservationId = reservationId == Guid.Empty ? null : reservationId
        };
    }

    /// <summary>
    /// Rebuilds the pricing snapshot locked at entry, peak schedule included (unreadable stored JSON reads as no window).
    /// </summary>
    /// <returns>The snapshot.</returns>
    public SessionPricingSnapshot GetPricingSnapshot() =>
        new(GraceMinutes, RoundingMinutes, FirstBlockMinutes, FirstBlockPriceVnd, HourlyPriceVnd, OvernightFeeVnd,
            ExtendedBlockMinutes, ExtendedBlockPriceVnd, OvernightStart, OvernightEnd, DynamicMultiplier,
            PeakWindowsJson is null ? null : PeakWindowJson.Deserialize(PeakWindowsJson),
            OccupancyMultiplier);

    /// <summary>
    /// Drops the peak schedule captured at entry so the stay is billed with the old whole-stay rule. Used for a stay
    /// under a booking made before time-segmented peak pricing (its price did not include any peak surcharge).
    /// </summary>
    public void UseWholeStayPricing()
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Phiên đỗ xe này đã kết thúc hoặc đã bị hủy.");
        }

        PeakWindowsJson = null;
        OccupancyMultiplier = null;
    }

    /// <summary>
    /// Fee of the stay if the vehicle left at <paramref name="checkOutTimeUtc"/>, with all its parts.
    /// </summary>
    /// <param name="checkOutTimeUtc">Exit time, UTC.</param>
    /// <returns>The fee breakdown (peak surcharge and lines included).</returns>
    public SessionFeeBreakdown CalculateFeeAt(DateTime checkOutTimeUtc) =>
        SessionFeeCalculator.CalculateDetailed(EntryTimeUtc, checkOutTimeUtc, GetPricingSnapshot());

    /// <summary>
    /// Fee of the stay if the vehicle left at <paramref name="checkOutTimeUtc"/>.
    /// </summary>
    /// <param name="checkOutTimeUtc">Exit time, UTC.</param>
    /// <returns>Minutes, fee in VND and duration text.</returns>
    public (int TotalMinutes, long FeeVnd, string FormattedDuration) EstimateFeeAt(DateTime checkOutTimeUtc)
    {
        var fee = CalculateFeeAt(checkOutTimeUtc);
        return (fee.TotalMinutes, fee.FeeVnd, fee.FormattedDuration);
    }

    /// <summary>
    /// Closes the session: records the exit and the fee (computed from the snapshot unless overridden) and the peak
    /// surcharge of the computed fee (none when a manager set the fee by hand).
    /// </summary>
    /// <param name="exitLicensePlate">Plate read at exit.</param>
    /// <param name="exitFullImagePath">Exit image path.</param>
    /// <param name="exitCroppedPlatePath">Cropped plate image path.</param>
    /// <param name="exitConfidence">Plate recognition confidence (0-100).</param>
    /// <param name="checkOutStaffId">Staff who checked out.</param>
    /// <param name="checkOutStaffName">Staff name.</param>
    /// <param name="exitTimeUtc">Exit time; now when null or before entry.</param>
    /// <param name="overriddenFeeVnd">Fee to charge instead of the computed one (prepaid booking, pass, staff).</param>
    /// <param name="notes">Note stored on the session.</param>
    /// <param name="feeSetManually">True when a manager typed the fee; the computed surcharge is then not recorded.</param>
    public void CompleteCheckOut(
        string exitLicensePlate,
        string? exitFullImagePath,
        string? exitCroppedPlatePath,
        double exitConfidence,
        Guid? checkOutStaffId = null,
        string? checkOutStaffName = null,
        DateTime? exitTimeUtc = null,
        long? overriddenFeeVnd = null,
        string? notes = null,
        bool feeSetManually = false)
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

        var fee = CalculateFeeAt(completedAtUtc);

        ExitLicensePlate = formattedExitPlate;
        NormalizedExitPlate = normalizedExit;
        ExitTimeUtc = completedAtUtc;
        ExitFullImagePath = exitFullImagePath;
        ExitCroppedPlatePath = exitCroppedPlatePath;
        ExitConfidence = Math.Clamp(exitConfidence, 0, 100);
        IsPlateMatched = string.Equals(NormalizedEntryPlate, normalizedExit, StringComparison.OrdinalIgnoreCase);
        CheckOutStaffId = checkOutStaffId;
        CheckOutStaffName = checkOutStaffName?.Trim();
        TotalDurationMinutes = fee.TotalMinutes;
        TotalFeeVnd = overriddenFeeVnd.HasValue && overriddenFeeVnd.Value >= 0 ? overriddenFeeVnd.Value : fee.FeeVnd;
        // SEC-SEG-04: a hand-set fee no longer contains the computed surcharge, so showing it would mislead staff.
        // The schedule snapshot (PeakWindowsJson) is kept for reconciliation.
        PeakSurchargeVnd = feeSetManually ? null : fee.PeakSurchargeVnd;
        Notes = notes?.Trim();
        Status = ParkingSessionStatus.Completed;
    }
}
