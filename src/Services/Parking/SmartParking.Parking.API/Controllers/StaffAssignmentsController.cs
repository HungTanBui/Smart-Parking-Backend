using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Older staff assignment routes, still used by the admin / manager staff pages. Admins act on every lot; a Manager
/// only on lots assigned to them (H1): both lots of a transfer, the lot of a revoked assignment, and only their own
/// lots in the list. Assigning follows the lot owner's route: only an active Staff account, one lot per person.
/// </summary>
[ApiController]
[Route("api/v1/staff-assignments")]
public class StaffAssignmentsController : ApiControllerBase
{
    public StaffAssignmentsController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Retrieves parking lots assigned to the current authenticated staff member.
    /// An Admin gets every active lot; a Manager gets the active lots assigned to them (M30).
    /// </summary>
    [HttpGet("my-lots")]
    [Authorize]
    public async Task<IActionResult> GetMyAssignedLots(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue || userId.Value == Guid.Empty)
        {
            throw new UnauthorizedException("Không xác định được danh tính nhân viên.");
        }

        var items = await Sender.Send(
            new GetMyAssignedLotsQuery(userId.Value, User.IsInRole("Admin"), User.IsInRole("Manager")),
            cancellationToken);

        var assignedLots = items.Select(l => new AssignedLotItemDto
        {
            LotId = l.LotId,
            LotName = l.LotName,
            LotCode = l.LotCode,
            LotAddress = l.LotAddress,
            Note = l.Note
        }).ToList();

        return Ok(ApiResponse<StaffMyLotsResponse>.Ok(new StaffMyLotsResponse { AssignedLots = assignedLots }));
    }

    /// <summary>
    /// Retrieves a filtered list of staff assignments for administrators and managers.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> GetAssignments(
        [FromQuery] Guid? parkingLotId,
        [FromQuery] Guid? staffUserId,
        [FromQuery] bool? activeOnly = true,
        CancellationToken cancellationToken = default)
    {
        var items = await Sender.Send(
            new GetStaffAssignmentsQuery(GetLotCaller(), parkingLotId, staffUserId, activeOnly),
            cancellationToken);

        return Ok(ApiResponse<List<StaffAssignmentDto>>.Ok(items.Select(ToDto).ToList()));
    }

    /// <summary>
    /// Assigns a staff member to an operational parking lot and broadcasts a real-time SignalR notification.
    /// </summary>
    [HttpPost("assign")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> AssignStaff(
        [FromBody] AssignStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var item = await Sender.Send(
            new AssignStaffCommand(GetLotCaller(), request.StaffUserId, request.ParkingLotId, request.Note),
            cancellationToken);

        return Ok(ApiResponse<StaffAssignmentDto>.Ok(ToDto(item), "Phân công nhân viên thành công."));
    }

    /// <summary>
    /// Transfers a staff member from their current parking lot to a target lot in real time.
    /// </summary>
    [HttpPost("transfer")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> TransferStaff(
        [FromBody] TransferStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var item = await Sender.Send(
            new TransferStaffCommand(GetLotCaller(), request.StaffUserId, request.TargetLotId, request.Note),
            cancellationToken);

        return Ok(ApiResponse<StaffAssignmentDto>.Ok(ToDto(item), $"Đã điều chuyển nhân viên sang bãi '{item.LotName}' thành công."));
    }

    /// <summary>
    /// Revokes an active staff assignment, transitioning the staff member to unassigned status and notifying via SignalR.
    /// </summary>
    [HttpPost("{id:guid}/revoke")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> RevokeAssignment(
        Guid id,
        [FromBody] RevokeAssignmentRequest? request,
        CancellationToken cancellationToken = default)
    {
        await Sender.Send(
            new RevokeStaffAssignmentCommand(GetLotCaller(), id, request?.Note),
            cancellationToken);

        return Ok(ApiResponse<object>.Ok(null!, "Đã thu hồi phân công bãi trực thành công."));
    }

    private static StaffAssignmentDto ToDto(StaffAssignmentItem a) => new()
    {
        Id = a.Id,
        StaffUserId = a.StaffUserId,
        ParkingLotId = a.ParkingLotId,
        LotName = a.LotName,
        LotCode = a.LotCode,
        AssignedFrom = a.AssignedFrom,
        AssignedTo = a.AssignedTo,
        IsActive = a.IsActive,
        AssignedBy = a.AssignedBy,
        Note = a.Note
    };

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var guid) ? guid : null;
    }
}

public class StaffMyLotsResponse
{
    public List<AssignedLotItemDto> AssignedLots { get; set; } = new();
}

public class AssignedLotItemDto
{
    public Guid LotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string LotCode { get; set; } = string.Empty;
    public string LotAddress { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public class StaffAssignmentDto
{
    public Guid Id { get; set; }
    public Guid StaffUserId { get; set; }
    public Guid ParkingLotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string LotCode { get; set; } = string.Empty;
    public DateTimeOffset AssignedFrom { get; set; }
    public DateTimeOffset? AssignedTo { get; set; }
    public bool IsActive { get; set; }
    public Guid? AssignedBy { get; set; }
    public string? Note { get; set; }
}

public class AssignStaffRequest
{
    public Guid StaffUserId { get; set; }
    public Guid ParkingLotId { get; set; }
    public string? Note { get; set; }
}

public class TransferStaffRequest
{
    public Guid StaffUserId { get; set; }
    public Guid TargetLotId { get; set; }
    public string? Note { get; set; }
}

public class RevokeAssignmentRequest
{
    public string? Note { get; set; }
}
