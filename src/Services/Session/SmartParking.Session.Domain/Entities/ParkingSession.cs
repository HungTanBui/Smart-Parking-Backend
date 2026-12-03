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
    public string? CheckoutPaymentStatus { get; private set; }
    public bool IsVehicleAutoPaymentCandidate => IsPlateMatched == true && OwnerUserId.HasValue && !string.IsNullOrEmpty(RegisteredVehicleId);

    /// <summary>Persists the unresolved payment state before calling Payment Service.</summary>
    public void MarkCheckoutPaymentPending() => CheckoutPaymentStatus = "Pending";

    /// <summary>Persists the confirmed method for the staff check-out screen.</summary>
    /// <param name="paidWithWallet">Whether payment settled through the wallet.</param>
    public void ResolveCheckoutPayment(bool paidWithWallet) => CheckoutPaymentStatus = paidWithWallet ? "Wallet" : null;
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

    /// <summary>Gets the scheduled end time (UTC) of the linked reservation, if any.</summary>
    public DateTime? BookedEndTimeUtc { get; private set; }

    /// <summary>Gets the UTC timestamp when a non-cancelled wrong-slot violation was reported for this session, if any.</summary>
    public DateTime? WrongSlotReportedAtUtc { get; private set; }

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
    /// <param name="bookedEndTimeUtc">Scheduled end time (UTC) of the linked reservation, if any.</param>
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
        Guid? reservationId = null,
        DateTime? bookedEndTimeUtc = null)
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
            TotalFeeVnd = 0,
            ReservationId = reservationId == Guid.Empty ? null : reservationId,
            BookedEndTimeUtc = bookedEndTimeUtc
        };
    }

    /// <summary>
    /// Rebuilds the pricing snapshot locked at entry, peak schedule included (unreadable stored JSON reads as no window).
    /// </summary>
    /// <returns>The snapshot.</returns>
    public SessionPricingSnapshot GetPricingSnapshot() =>
        new(GraceMinutes, RoundingMinutes, FirstBlockMinutes, FirstBlockPriceVnd, HourlyPriceVnd, OvernightFeeVnd,
            ExtendedBlockMinutes, ExtendedBlockPriceVnd, OvernightStart, OvernightEnd, DynamicMultiplier,
            PeakWindowsJson is null ? null : PeakWindowJson.Deserialize(PeakWindowsJson));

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
    }

    /// <summary>
    /// Fee of the stay if the vehicle left at <paramref name="checkOutTimeUtc"/>, including any overstay or wrong-slot
    /// penalty surcharge (doubling the parking fee over the penalty period).
    /// </summary>
    /// <param name="checkOutTimeUtc">Exit time, UTC.</param>
    /// <returns>The fee breakdown (peak surcharge, penalty surcharge, and lines included).</returns>
    public SessionFeeBreakdown CalculateFeeAt(DateTime checkOutTimeUtc) =>
        CalculateFeeAt(checkOutTimeUtc, GetPricingSnapshot());

    /// <summary>
    /// Fee of the stay if the vehicle left at <paramref name="checkOutTimeUtc"/> using an explicit pricing snapshot,
    /// including any overstay or wrong-slot penalty surcharge.
    /// </summary>
    /// <param name="checkOutTimeUtc">Exit time, UTC.</param>
    /// <param name="pricing">Pricing snapshot to evaluate against.</param>
    /// <returns>The fee breakdown with penalty surcharge applied when applicable.</returns>
    public SessionFeeBreakdown CalculateFeeAt(DateTime checkOutTimeUtc, SessionPricingSnapshot pricing)
    {
        var baseBreakdown = SessionFeeCalculator.CalculateDetailed(EntryTimeUtc, checkOutTimeUtc, pricing);
        var penaltyStart = ResolvePenaltyStartUtc(checkOutTimeUtc);
        if (!penaltyStart.HasValue)
        {
            return baseBreakdown;
        }

        // Subtract the fee accrued up to penalty start from the full stay fee so the penalty period is billed twice.
        var feeBeforePenalty = penaltyStart.Value <= EntryTimeUtc
            ? 0L
            : SessionFeeCalculator.CalculateDetailed(EntryTimeUtc, penaltyStart.Value, pricing).FeeVnd;
        var surcharge = Math.Max(0L, baseBreakdown.FeeVnd - feeBeforePenalty);

        return baseBreakdown with
        {
            FeeVnd = baseBreakdown.FeeVnd + surcharge,
            PenaltySurchargeVnd = surcharge,
            PenaltyStartUtc = penaltyStart.Value
        };
    }

    private DateTime? ResolvePenaltyStartUtc(DateTime checkOutTimeUtc)
    {
        DateTime? earliest = null;

        if (BookedEndTimeUtc is { } bookedEnd && checkOutTimeUtc > bookedEnd)
        {
            earliest = bookedEnd;
        }

        if (WrongSlotReportedAtUtc is { } wrongSlotAt &&
            checkOutTimeUtc > wrongSlotAt &&
            (!earliest.HasValue || wrongSlotAt < earliest.Value))
        {
            earliest = wrongSlotAt;
        }

        return earliest;
    }

    /// <summary>
    /// Records when a wrong-slot violation was reported so parking fees from that instant onward are doubled.
    /// Keeps an earlier report timestamp if already set.
    /// </summary>
    /// <param name="atUtc">UTC timestamp when the wrong-slot violation was reported.</param>
    public void MarkWrongSlotReported(DateTime atUtc)
    {
        var utc = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc);
        if (!WrongSlotReportedAtUtc.HasValue || utc < WrongSlotReportedAtUtc.Value)
        {
            WrongSlotReportedAtUtc = utc;
        }
    }

    /// <summary>
    /// Clears the wrong-slot violation start timestamp when the pending wrong-slot report is cancelled.
    /// </summary>
    public void ClearWrongSlotReported()
    {
        WrongSlotReportedAtUtc = null;
    }

    /// <summary>
    /// Extends the booked end time of an active session after a reservation extension.
    /// </summary>
    /// <param name="newEndUtc">New booked end time (UTC), which must be strictly later than the current end or entry time.</param>
    /// <exception cref="InvalidOperationException">Thrown when the session is no longer active.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="newEndUtc"/> is not later than the current booked end or entry time.</exception>
    public void ExtendBookedEnd(DateTime newEndUtc)
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Phiên đỗ xe này đã kết thúc hoặc đã bị hủy.");
        }

        var normalizedEnd = DateTime.SpecifyKind(newEndUtc, DateTimeKind.Utc);
        if (BookedEndTimeUtc.HasValue && normalizedEnd <= BookedEndTimeUtc.Value)
        {
            throw new ArgumentException("Thời gian kết thúc mới phải muộn hơn thời gian kết thúc đặt chỗ hiện tại.", nameof(newEndUtc));
        }

        if (!BookedEndTimeUtc.HasValue && normalizedEnd <= EntryTimeUtc)
        {
            throw new ArgumentException("Thời gian kết thúc mới phải muộn hơn thời điểm xe vào bãi.", nameof(newEndUtc));
        }

        BookedEndTimeUtc = normalizedEnd;
    }

    /// <summary>Links an overlapping booking to a walk-in stay for prepaid credit.</summary>
    /// <param name="reservationId">Reservation to link.</param>
    /// <param name="bookedEndTimeUtc">Optional scheduled end time (UTC) of the linked reservation.</param>
    public void LinkReservation(Guid reservationId, DateTime? bookedEndTimeUtc = null)
    {
        if (ReservationId == null && reservationId != Guid.Empty)
        {
            ReservationId = reservationId;
            if (bookedEndTimeUtc.HasValue)
            {
                BookedEndTimeUtc = bookedEndTimeUtc;
            }
        }
    }

    /// <summary>
    /// Closes the session: records the exit, duration, and fee (computed from the snapshot unless overridden or
    /// flagged for offline reconciliation) and records the computed peak surcharge when not overridden/pending.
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
    /// <param name="feePendingReconciliation">True when Booking lookup failed transiently and final fee must be reconciled asynchronously against <paramref name="exitTimeUtc"/>.</param>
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
        bool feePendingReconciliation = false,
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
        FeePendingReconciliation = feePendingReconciliation;
        FeeReconciledAtUtc = null;
        TotalFeeVnd = feePendingReconciliation
            ? 0
            : (overriddenFeeVnd.HasValue && overriddenFeeVnd.Value >= 0 ? overriddenFeeVnd.Value : fee.FeeVnd);
        // SEC-SEG-04: a hand-set or pending-reconciliation fee no longer contains the computed surcharge, so showing it would mislead staff.
        // The schedule snapshot (PeakWindowsJson) is kept for reconciliation.
        PeakSurchargeVnd = feeSetManually || feePendingReconciliation ? null : fee.PeakSurchargeVnd;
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

    /// <summary>
    /// Extends the booked end time (UTC) for an active parking session that is prepaid under a reservation.
    /// </summary>
    /// <param name="newBookedEndTimeUtc">The updated scheduled end timestamp in UTC.</param>
    public void ExtendBookedEndTime(DateTime newBookedEndTimeUtc)
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Chỉ có thể gia hạn phiên đỗ xe đang hoạt động.");
        }

        var normalizedNewEnd = DateTime.SpecifyKind(newBookedEndTimeUtc, DateTimeKind.Utc);
        var baseline = DateTime.SpecifyKind(BookedEndTimeUtc ?? EntryTimeUtc, DateTimeKind.Utc);
        if (normalizedNewEnd <= baseline)
        {
            throw new ArgumentOutOfRangeException(
                nameof(newBookedEndTimeUtc),
                "Thời điểm kết thúc mới phải lớn hơn thời điểm kết thúc hiện tại.");
        }

        BookedEndTimeUtc = normalizedNewEnd;
    }

    /// <summary>
    /// Marks an active parking session as cancelled (e.g., administrative voiding before check-out).
    /// </summary>
    /// <param name="reason">Optional cancellation reason recorded in notes.</param>
    public void MarkAsCancelled(string? reason = null)
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Chỉ có thể hủy phiên đỗ xe đang hoạt động.");
        }

        Status = ParkingSessionStatus.Cancelled;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            Notes = reason.Trim();
        }
    }

    /// <summary>
    /// Determines whether this session qualifies for a pre-expiry warning at <paramref name="nowUtc"/>.
    /// Only open (<see cref="ParkingSessionStatus.Active"/>) sessions with an owner and a booked end time qualify.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="warningMinutes">Reminder lead time in minutes (must be positive).</param>
    /// <returns><c>true</c> if the session is inside the pre-expiry window and before <see cref="BookedEndTimeUtc"/>.</returns>
    public bool ShouldTriggerPreExpiryReminder(DateTime nowUtc, int warningMinutes)
    {
        if (Status != ParkingSessionStatus.Active ||
            !OwnerUserId.HasValue ||
            BookedEndTimeUtc is not { } bookedEnd ||
            warningMinutes <= 0)
        {
            return false;
        }

        var now = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(bookedEnd, DateTimeKind.Utc);
        return now < end && (end - now) <= TimeSpan.FromMinutes(warningMinutes);
    }

    /// <summary>Detaches the current assignment and starts the existing wrong-slot fee calculation.</summary>
    /// <param name="reportedAtUtc">Timestamp captured by the violation record.</param>
    public void ReleaseWrongSlotAssignment(DateTime reportedAtUtc)
    {
        if (Status != ParkingSessionStatus.Active)
            throw new InvalidOperationException("Lượt gửi xe đã kết thúc.");
        MarkWrongSlotReported(reportedAtUtc);
        SlotId = Guid.Empty;
        SlotCode = string.Empty;
        MarkSlotReleased();
    }

    /// <summary>
    /// Relocates an active parking session to an assigned penalty-zone slot after staff confirms physical relocation.
    /// </summary>
    /// </summary>
    /// <param name="penaltySlotId">The target penalty-zone slot identifier.</param>
    /// <param name="penaltySlotCode">The target penalty-zone slot code.</param>
    /// <exception cref="InvalidOperationException">Thrown when the session is no longer active.</exception>
    public void RelocateToPenaltySlot(Guid penaltySlotId, string penaltySlotCode)
    {
        if (Status != ParkingSessionStatus.Active)
        {
            throw new InvalidOperationException("Chỉ có thể di dời phiên gửi xe đang hoạt động.");
        }

        SlotId = penaltySlotId;
        SlotCode = penaltySlotCode.Trim().ToUpperInvariant();
    }
}
