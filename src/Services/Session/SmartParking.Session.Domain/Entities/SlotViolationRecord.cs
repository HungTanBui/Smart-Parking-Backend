using SmartParking.Session.Domain.Enums;

namespace SmartParking.Session.Domain.Entities;

/// <summary>
/// Records a wrong-slot parking incident and tracks the 2-step relocation of the vehicle to a penalty-zone slot.
/// </summary>
public class SlotViolationRecord
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid SessionId { get; private set; }

    public string LicensePlate { get; private set; } = string.Empty;
    public string NormalizedPlate { get; private set; } = string.Empty;

    public Guid OriginalSlotId { get; private set; }
    public string OriginalSlotCode { get; private set; } = string.Empty;

    public Guid MisplacedSlotId { get; private set; }
    public string MisplacedSlotCode { get; private set; } = string.Empty;

    public Guid TargetPenaltySlotId { get; private set; }
    public string TargetPenaltySlotCode { get; private set; } = string.Empty;

    public ViolationRelocationStatus Status { get; private set; } = ViolationRelocationStatus.PendingRelocation;
    public ViolationType Type { get; private set; } = ViolationType.WrongSlot;

    public Guid ReportedByStaffId { get; private set; }
    public string? ReportedByStaffName { get; private set; }
    public DateTime ReportedAtUtc { get; private set; }

    public Guid? RelocatedByStaffId { get; private set; }
    public string? RelocatedByStaffName { get; private set; }
    public DateTime? RelocatedAtUtc { get; private set; }

    public string? Notes { get; private set; }

    public ParkingSession Session { get; private set; } = null!;

    private SlotViolationRecord() { }

    /// <summary>
    /// Creates a new wrong-slot violation record in <see cref="ViolationRelocationStatus.PendingRelocation"/> status.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="sessionId">Active parking session identifier.</param>
    /// <param name="licensePlate">Formatted license plate.</param>
    /// <param name="normalizedPlate">Normalized alphanumeric license plate.</param>
    /// <param name="originalSlotId">Original slot identifier assigned to the session.</param>
    /// <param name="originalSlotCode">Original slot code assigned to the session.</param>
    /// <param name="misplacedSlotId">Slot identifier where the vehicle was wrongly parked.</param>
    /// <param name="misplacedSlotCode">Slot code where the vehicle was wrongly parked.</param>
    /// <param name="targetPenaltySlotId">Assigned penalty-zone slot identifier.</param>
    /// <param name="targetPenaltySlotCode">Assigned penalty-zone slot code.</param>
    /// <param name="reportedByStaffId">Staff user identifier reporting the violation.</param>
    /// <param name="reportedByStaffName">Optional staff display name.</param>
    /// <param name="notes">Optional staff notes.</param>
    /// <returns>The created <see cref="SlotViolationRecord"/>.</returns>
    public static SlotViolationRecord CreatePending(
        Guid parkingLotId,
        Guid sessionId,
        string licensePlate,
        string normalizedPlate,
        Guid originalSlotId,
        string originalSlotCode,
        Guid misplacedSlotId,
        string misplacedSlotCode,
        Guid targetPenaltySlotId,
        string targetPenaltySlotCode,
        Guid reportedByStaffId,
        string? reportedByStaffName,
        string? notes = null)
    {
        return new SlotViolationRecord
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            SessionId = sessionId,
            LicensePlate = licensePlate.Trim(),
            NormalizedPlate = normalizedPlate.Trim().ToUpperInvariant(),
            OriginalSlotId = originalSlotId,
            OriginalSlotCode = originalSlotCode.Trim().ToUpperInvariant(),
            MisplacedSlotId = misplacedSlotId,
            MisplacedSlotCode = misplacedSlotCode.Trim().ToUpperInvariant(),
            TargetPenaltySlotId = targetPenaltySlotId,
            TargetPenaltySlotCode = targetPenaltySlotCode.Trim().ToUpperInvariant(),
            Status = ViolationRelocationStatus.PendingRelocation,
            Type = ViolationType.WrongSlot,
            ReportedByStaffId = reportedByStaffId,
            ReportedByStaffName = string.IsNullOrWhiteSpace(reportedByStaffName) ? null : reportedByStaffName.Trim(),
            ReportedAtUtc = DateTime.UtcNow,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };
    }

    /// <summary>Stages a wrong-slot release before changing the slot in Parking.</summary>
    public void StageSlotRelease()
    {
        Status = ViolationRelocationStatus.PendingSlotRelease;
    }

    /// <summary>Records the final outcome of the Parking release.</summary>
    /// <param name="released">Whether Parking committed the release.</param>
    public void FinishSlotRelease(bool released)
    {
        if (Status != ViolationRelocationStatus.PendingSlotRelease)
            throw new InvalidOperationException("Yêu cầu gỡ ô đã được xử lý.");
        Status = released ? ViolationRelocationStatus.Penalized : ViolationRelocationStatus.Cancelled;
    }

    /// <summary>
    /// Creates an overstay relocation violation record in <see cref="ViolationRelocationStatus.PendingRelocation"/> status,
    /// using the session's own slot as both the original and misplaced slot.
    /// </summary>
    /// <param name="session">The overstaying active parking session.</param>
    /// <param name="penaltySlotId">Assigned penalty-zone slot identifier.</param>
    /// <param name="penaltySlotCode">Assigned penalty-zone slot code.</param>
    /// <param name="nowUtc">Current UTC timestamp when the overstay relocation order is created.</param>
    /// <returns>The created <see cref="SlotViolationRecord"/> of type <see cref="ViolationType.Overstay"/>.</returns>
    public static SlotViolationRecord CreateOverstayPending(
        ParkingSession session,
        Guid penaltySlotId,
        string penaltySlotCode,
        DateTime nowUtc)
    {
        var slotCode = session.SlotCode.Trim().ToUpperInvariant();
        return new SlotViolationRecord
        {
            Id = Guid.NewGuid(),
            ParkingLotId = session.ParkingLotId,
            SessionId = session.Id,
            LicensePlate = session.EntryLicensePlate.Trim(),
            NormalizedPlate = session.NormalizedEntryPlate.Trim().ToUpperInvariant(),
            OriginalSlotId = session.SlotId,
            OriginalSlotCode = slotCode,
            MisplacedSlotId = session.SlotId,
            MisplacedSlotCode = slotCode,
            TargetPenaltySlotId = penaltySlotId,
            TargetPenaltySlotCode = penaltySlotCode.Trim().ToUpperInvariant(),
            Status = ViolationRelocationStatus.PendingRelocation,
            Type = ViolationType.Overstay,
            ReportedByStaffId = Guid.Empty,
            ReportedByStaffName = "Hệ thống",
            ReportedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc),
            Notes = "Tự động tạo lệnh di dời do quá giờ đặt chỗ."
        };
    }

    /// <summary>
    /// Marks the violation as <see cref="ViolationRelocationStatus.Relocated"/> after staff moves the vehicle to the penalty slot.
    /// </summary>
    /// <param name="staffId">Staff user identifier confirming the relocation.</param>
    /// <param name="staffName">Optional staff display name.</param>
    /// <param name="notes">Optional additional notes.</param>
    /// <exception cref="InvalidOperationException">Thrown when the record is not in <see cref="ViolationRelocationStatus.PendingRelocation"/>.</exception>
    public void MarkRelocated(Guid staffId, string? staffName, string? notes = null)
    {
        if (Status != ViolationRelocationStatus.PendingRelocation)
        {
            throw new InvalidOperationException("Chỉ có thể xác nhận di dời cho báo cáo đang chờ xử lý.");
        }

        Status = ViolationRelocationStatus.Relocated;
        RelocatedByStaffId = staffId;
        RelocatedByStaffName = string.IsNullOrWhiteSpace(staffName) ? null : staffName.Trim();
        RelocatedAtUtc = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(notes))
        {
            Notes = string.IsNullOrWhiteSpace(Notes) ? notes.Trim() : $"{Notes} | {notes.Trim()}";
        }
    }

    /// <summary>
    /// Cancels a pending wrong-slot report before relocation occurs.
    /// </summary>
    /// <param name="staffId">Staff user identifier cancelling the report.</param>
    /// <param name="staffName">Optional staff display name.</param>
    /// <param name="reason">Optional cancellation reason.</param>
    /// <exception cref="InvalidOperationException">Thrown when the record is not in <see cref="ViolationRelocationStatus.PendingRelocation"/>.</exception>
    public void Cancel(Guid staffId, string? staffName, string? reason = null)
    {
        if (Status != ViolationRelocationStatus.PendingRelocation)
        {
            throw new InvalidOperationException("Chỉ có thể hủy báo cáo đang chờ di dời.");
        }

        Status = ViolationRelocationStatus.Cancelled;
        RelocatedByStaffId = staffId;
        RelocatedByStaffName = string.IsNullOrWhiteSpace(staffName) ? null : staffName.Trim();
        RelocatedAtUtc = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(reason))
        {
            Notes = string.IsNullOrWhiteSpace(Notes) ? $"Hủy: {reason.Trim()}" : $"{Notes} | Hủy: {reason.Trim()}";
        }
    }
}
