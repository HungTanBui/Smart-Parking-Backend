using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;

namespace SmartParking.Session.Application.Features.Violations;

/// <summary>DTO representing a wrong-slot parking violation and relocation record.</summary>
public sealed record SlotViolationDto(
    Guid Id,
    Guid ParkingLotId,
    Guid SessionId,
    string SessionCode,
    string LicensePlate,
    Guid OriginalSlotId,
    string OriginalSlotCode,
    Guid MisplacedSlotId,
    string MisplacedSlotCode,
    Guid TargetPenaltySlotId,
    string TargetPenaltySlotCode,
    string Status,
    Guid ReportedByStaffId,
    string? ReportedByStaffName,
    DateTime ReportedAtUtc,
    Guid? RelocatedByStaffId,
    string? RelocatedByStaffName,
    DateTime? RelocatedAtUtc,
    string? Notes,
    string Type = nameof(ViolationType.WrongSlot))
{
    /// <summary>Maps a <see cref="SlotViolationRecord"/> entity to a <see cref="SlotViolationDto"/>.</summary>
    /// <param name="record">The domain violation record.</param>
    /// <returns>The mapped DTO.</returns>
    public static SlotViolationDto From(SlotViolationRecord record) => new(
        record.Id,
        record.ParkingLotId,
        record.SessionId,
        record.Session?.SessionCode ?? string.Empty,
        record.LicensePlate,
        record.OriginalSlotId,
        record.OriginalSlotCode,
        record.MisplacedSlotId,
        record.MisplacedSlotCode,
        record.TargetPenaltySlotId,
        record.TargetPenaltySlotCode,
        record.Status.ToString(),
        record.ReportedByStaffId,
        record.ReportedByStaffName,
        DateTime.SpecifyKind(record.ReportedAtUtc, DateTimeKind.Utc),
        record.RelocatedByStaffId,
        record.RelocatedByStaffName,
        record.RelocatedAtUtc.HasValue ? DateTime.SpecifyKind(record.RelocatedAtUtc.Value, DateTimeKind.Utc) : null,
        record.Notes,
        record.Type.ToString());
}
