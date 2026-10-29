namespace SmartParking.Parking.API.DTOs;

/// <summary>Body of POST /api/v1/manager/parking-lots/{lotId}/staff: who to put on duty and an optional shift note.</summary>
public class AssignLotStaffRequest
{
    public Guid StaffUserId { get; init; }
    public string? Note { get; init; }
}

/// <summary>Body of PATCH /api/v1/manager/parking-lots/{lotId}/staff/{staffUserId}: the new shift note (empty clears it).</summary>
public class UpdateLotStaffNoteRequest
{
    public string? Note { get; init; }
}
