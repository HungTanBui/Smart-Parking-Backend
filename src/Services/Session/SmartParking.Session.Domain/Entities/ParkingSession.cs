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

    /// <summary>Gets whether check-out completed with Booking unavailable and fee pending asynchronous reconciliation.</summary>
    public bool FeePendingReconciliation { get; private set; }

    /// <summary>Gets the UTC timestamp when a pending check-out fee was finalized, if any.</summary>
    public DateTime? FeeReconciledAtUtc { get; private set; }

    /// <summary>Gets whether Parking confirmed the slot release for this session.</summary>
    public bool SlotReleased { get; private set; }

    /// <summary>Gets whether Booking acknowledged reservation completion (or skipped for monthly pass).</summary>
    public bool BookingCompleted { get; private set; }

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

    /// <summary>
    /// Completes an active parking session at vehicle check-out, recording exit telemetry, timestamp, and fee
    /// (or flagging the session for offline fee reconciliation if Booking cannot be reached).
    /// </summary>
    /// <param name="exitLicensePlate">License plate read or entered at the exit gate.</param>
    /// <param name="exitFullImagePath">Optional stored full-frame exit image path.</param>
    /// <param name="exitCroppedPlatePath">Optional stored cropped exit plate image path.</param>
    /// <param name="exitConfidence">Vision OCR confidence score (0-100).</param>
    /// <param name="checkOutStaffId">Optional staff operator identifier.</param>
    /// <param name="checkOutStaffName">Optional staff display name.</param>
    /// <param name="exitTimeUtc">Check-out timestamp in UTC (defaults to current UTC time).</param>
    /// <param name="overriddenFeeVnd">Optional server-computed prepaid-adjusted or manager-overridden fee in VND.</param>
    /// <param name="notes">Optional operator or billing note.</param>
    /// <param name="feePendingReconciliation">True when Booking lookup failed transiently and final fee must be reconciled asynchronously against <paramref name="exitTimeUtc"/>.</param>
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
        bool feePendingReconciliation = false)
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
        FeePendingReconciliation = feePendingReconciliation;
        FeeReconciledAtUtc = null;
        TotalFeeVnd = feePendingReconciliation
            ? 0
            : (overriddenFeeVnd.HasValue && overriddenFeeVnd.Value >= 0 ? overriddenFeeVnd.Value : calculatedFeeVnd);
        Notes = feePendingReconciliation
            ? (string.IsNullOrWhiteSpace(notes)
                ? "Đang đối soát quyền lợi đặt trước/vé tháng từ Booking Service theo thời điểm xe ra."
                : notes.Trim())
            : notes?.Trim();
        Status = ParkingSessionStatus.Completed;
    }

    /// <summary>
    /// Finalizes the session fee once Booking Service availability recovers, preserving the original exit timestamp.
    /// Returns <c>false</c> when the session was not pending reconciliation so retries are idempotent.
    /// </summary>
    /// <param name="finalFeeVnd">Final collectible fee in VND computed using original check-out time and prepaid evidence.</param>
    /// <param name="resolvedReservationId">Optional matched reservation identifier for legacy unlinked sessions.</param>
    /// <param name="note">Optional updated billing explanation note.</param>
    /// <param name="reconciledAtUtc">UTC timestamp when reconciliation completed.</param>
    /// <returns><c>true</c> if the pending fee was applied; <c>false</c> if already reconciled.</returns>
    public bool ApplyReconciledFee(long finalFeeVnd, Guid? resolvedReservationId, string? note, DateTime reconciledAtUtc)
    {
        if (!FeePendingReconciliation)
        {
            return false;
        }

        TotalFeeVnd = Math.Max(0, finalFeeVnd);
        FeePendingReconciliation = false;
        FeeReconciledAtUtc = reconciledAtUtc;
        if ((!ReservationId.HasValue || ReservationId.Value == Guid.Empty) &&
            resolvedReservationId is { } resId &&
            resId != Guid.Empty)
        {
            ReservationId = resId;
        }

        if (!string.IsNullOrWhiteSpace(note))
        {
            Notes = note.Trim();
        }
        else if (Notes == "Đang đối soát quyền lợi đặt trước/vé tháng từ Booking Service theo thời điểm xe ra.")
        {
            Notes = null;
        }

        return true;
    }

    /// <summary>
    /// Marks that Parking Service confirmed slot release for this session.
    /// </summary>
    public void MarkSlotReleased()
    {
        SlotReleased = true;
    }

    /// <summary>
    /// Marks that Booking Service completion (or intentional monthly pass preservation) succeeded for this session.
    /// </summary>
    public void MarkBookingCompleted()
    {
        BookingCompleted = true;
    }
}
