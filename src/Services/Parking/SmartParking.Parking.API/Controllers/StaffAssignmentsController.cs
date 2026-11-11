using SmartParking.Shared.Contracts.Responses;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Parking.Application.Interfaces;
using MediatR;
using NotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;
using SmartParking.Shared.Contracts.Errors;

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
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;
    private readonly LotAccess _lotAccess;
    private readonly IStaffAssignmentWriter _writer;
    private readonly IStaffDirectory _directory;

    public StaffAssignmentsController(
        IStaffAssignmentRepository assignmentRepository,
        IParkingLotRepository lotRepository,
        IHubContext<ParkingHub, IParkingHubClient> hubContext,
        ISender sender,
        LotAccess lotAccess,
        IStaffAssignmentWriter writer,
        IStaffDirectory directory) : base(sender)
    {
        _assignmentRepository = assignmentRepository;
        _lotRepository = lotRepository;
        _hubContext = hubContext;
        _lotAccess = lotAccess;
        _writer = writer;
        _directory = directory;
    }

    /// <summary>
    /// Retrieves parking lots assigned to the current authenticated staff member.
    /// An Admin gets every active lot; a Manager gets the active lots assigned to them (M30).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the assigned parking lot details.</returns>
    [HttpGet("my-lots")]
    [Authorize]
    public async Task<IActionResult> GetMyAssignedLots(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();

        if (!userId.HasValue || userId.Value == Guid.Empty)
        {

            throw new UnauthorizedException("Không xác định được danh tính nhân viên.");

        }

        var isAdmin = User.IsInRole("Admin");
        if (isAdmin || User.IsInRole("Manager"))
        {
            var allLots = await _lotRepository.GetAllAsync(cancellationToken);
            var lotItems = allLots
                .Where(l => l.IsActive && (isAdmin || l.ManagerId == userId.Value))
                .Select(lot => new AssignedLotItemDto
                {
                    LotId = lot.Id,
                    LotName = lot.Name,
                    LotCode = lot.Code,
                    LotAddress = lot.Address
                }).ToList();

            return Ok(ApiResponse<StaffMyLotsResponse>.Ok(new StaffMyLotsResponse { AssignedLots = lotItems }));
        }

        var assignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(userId.Value, cancellationToken);
        var staffLotItems = new List<AssignedLotItemDto>();

        foreach (var a in assignments)
        {
            var lot = a.ParkingLot;
            if (lot == null) continue;

            staffLotItems.Add(new AssignedLotItemDto
            {
                LotId = lot.Id,
                LotName = lot.Name,
                LotCode = lot.Code,
                LotAddress = lot.Address,
                Note = a.Note
            });
        }

        return Ok(ApiResponse<StaffMyLotsResponse>.Ok(new StaffMyLotsResponse { AssignedLots = staffLotItems }));
    }

    /// <summary>
    /// Retrieves a filtered list of staff assignments for administrators and managers. A Manager only sees the lots
    /// assigned to them; filtering by another lot is 403.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot ID filter.</param>
    /// <param name="staffUserId">Optional staff user ID filter.</param>
    /// <param name="activeOnly">Flag indicating whether to return only active assignments.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing a list of staff assignment DTOs.</returns>
    [HttpGet]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> GetAssignments(
        [FromQuery] Guid? parkingLotId,
        [FromQuery] Guid? staffUserId,
        [FromQuery] bool? activeOnly = true,
        CancellationToken cancellationToken = default)
    {
        var caller = GetLotCaller();
        HashSet<Guid>? visibleLots = null;
        if (!caller.IsAdmin)
        {
            if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
            {
                await EnsureCanManageAsync(caller, parkingLotId.Value, cancellationToken);
            }
            else
            {
                visibleLots = (await _lotRepository.GetAllAsync(cancellationToken))
                    .Where(l => l.ManagerId == caller.UserId)
                    .Select(l => l.Id)
                    .ToHashSet();
            }
        }

        var assignments = await _assignmentRepository.GetAllAssignmentsAsync(parkingLotId, staffUserId, activeOnly, cancellationToken);
        var dtos = assignments
            .Where(a => visibleLots == null || visibleLots.Contains(a.ParkingLotId))
            .Select(ToDto)
            .ToList();

        return Ok(ApiResponse<List<StaffAssignmentDto>>.Ok(dtos));
    }

    /// <summary>
    /// Assigns a staff member to an operational parking lot and broadcasts a real-time SignalR notification.
    /// Same rules as the lot owner's route: a Manager only at their own lot (403), only an active Staff account
    /// (400 STAFF_NOT_ELIGIBLE), and only someone not on duty at any lot (400 STAFF_ALREADY_ASSIGNED).
    /// </summary>
    /// <param name="request">The assignment request containing StaffUserId, ParkingLotId, and optional note.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the newly created staff assignment DTO.</returns>
    [HttpPost("assign")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> AssignStaff(
        [FromBody] AssignStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.StaffUserId == Guid.Empty || request.ParkingLotId == Guid.Empty)
        {

            throw new BusinessRuleException("StaffUserId và ParkingLotId không được để trống.", CommonErrorCodes.ValidationError);

        }

        var lot = await _lotRepository.GetByIdAsync(request.ParkingLotId, cancellationToken);
        if (lot == null)
        {

            throw new NotFoundException(CommonErrorCodes.NotFound, "parkingLotId", "Không tìm thấy bãi đỗ xe mục tiêu.");

        }

        var caller = GetLotCaller();
        await EnsureCanManageAsync(caller, lot.Id, cancellationToken);

        await Sender.Send(new AssignLotStaffCommand(lot.Id, request.StaffUserId, request.Note, caller.UserId), cancellationToken);
        var assignment = (await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken))
            .First(a => a.ParkingLotId == lot.Id);

        // Phát sự kiện SignalR tới nhân viên
        var notification = new StaffAssignmentNotificationDto
        {
            StaffUserId = request.StaffUserId,
            ParkingLotId = lot.Id,
            LotName = lot.Name,
            LotCode = lot.Code,
            Note = assignment.Note,
            EffectiveTime = assignment.AssignedFrom
        };

        await _hubContext.Clients.Group($"staff_{request.StaffUserId}").StaffAssignmentChanged(notification);
        await _hubContext.Clients.All.StaffAssignmentChanged(notification);

        assignment.SetParkingLot(lot);
        return Ok(ApiResponse<StaffAssignmentDto>.Ok(ToDto(assignment), "Phân công nhân viên thành công."));
    }

    /// <summary>
    /// Transfers a staff member from their current parking lot to a target lot in real time.
    /// Ends the previous active assignments and creates the new one in a single transaction, then pushes SignalR
    /// live updates. A Manager must manage the target lot and every lot the person is on duty at (403).
    /// </summary>
    /// <param name="request">The transfer request containing StaffUserId, TargetLotId, and optional note.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the new staff assignment DTO.</returns>
    [HttpPost("transfer")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> TransferStaff(
        [FromBody] TransferStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.StaffUserId == Guid.Empty || request.TargetLotId == Guid.Empty)
        {

            throw new BusinessRuleException("StaffUserId và TargetLotId không được để trống.", CommonErrorCodes.ValidationError);

        }

        var targetLot = await _lotRepository.GetByIdAsync(request.TargetLotId, cancellationToken);
        if (targetLot == null)
        {

            throw new NotFoundException(CommonErrorCodes.NotFound, "parkingLotId", "Không tìm thấy bãi đỗ xe mục tiêu.");

        }

        var caller = GetLotCaller();
        await EnsureCanManageAsync(caller, targetLot.Id, cancellationToken);

        var currentAssignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken);
        foreach (var sourceLotId in currentAssignments.Select(a => a.ParkingLotId).Distinct())
        {
            await EnsureCanManageAsync(caller, sourceLotId, cancellationToken);
        }

        await LotStaffEligibility.EnsureAssignableAsync(_directory, request.StaffUserId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note;
        var newAssignment = StaffAssignment.Create(request.StaffUserId, request.TargetLotId, caller.UserId, note, now);
        var moved = await _writer.TryTransferAsync(
            currentAssignments.Select(a => a.Id).ToList(), newAssignment, $"Điều chuyển sang bãi {targetLot.Name}", cancellationToken);
        if (!moved)
        {
            // The person's assignments changed after the ownership check; asking the caller to retry is safer than guessing
            throw new ConflictException(ManagerStaffMessages.AlreadyAssigned, ErrorCodes.StaffAlreadyAssigned);
        }

        // 3. Bắn SignalR thông báo điều chuyển nóng (Live Transfer) tới nhân viên
        var notification = new StaffAssignmentNotificationDto
        {
            StaffUserId = request.StaffUserId,
            ParkingLotId = targetLot.Id,
            LotName = targetLot.Name,
            LotCode = targetLot.Code,
            Note = request.Note,
            EffectiveTime = now
        };

        await _hubContext.Clients.Group($"staff_{request.StaffUserId}").StaffAssignmentChanged(notification);
        await _hubContext.Clients.All.StaffAssignmentChanged(notification);

        newAssignment.SetParkingLot(targetLot);
        return Ok(ApiResponse<StaffAssignmentDto>.Ok(ToDto(newAssignment), $"Đã điều chuyển nhân viên sang bãi '{targetLot.Name}' thành công."));
    }

    /// <summary>
    /// Revokes an active staff assignment, transitioning the staff member to unassigned status and notifying via SignalR.
    /// A Manager may only revoke assignments at lots assigned to them (403).
    /// </summary>
    /// <param name="id">The unique identifier of the assignment to revoke.</param>
    /// <param name="request">Optional request containing the reason or note for revocation.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result indicating success.</returns>
    [HttpPost("{id:guid}/revoke")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> RevokeAssignment(
        Guid id,
        [FromBody] RevokeAssignmentRequest? request,
        CancellationToken cancellationToken = default)
    {
        var assignment = await _assignmentRepository.GetByIdAsync(id, cancellationToken);
        if (assignment == null)
        {

            throw new NotFoundException(CommonErrorCodes.NotFound, "id", "Không tìm thấy thông tin phân công.");

        }

        await EnsureCanManageAsync(GetLotCaller(), assignment.ParkingLotId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        assignment.Deactivate(now, request?.Note ?? "Quản trị viên thu hồi phân công bãi trực");
        await _assignmentRepository.UpdateAsync(assignment, cancellationToken);

        // Bắn SignalR thông báo điều chuyển nóng (chuyển sang unassigned)
        var notification = new StaffAssignmentNotificationDto
        {
            StaffUserId = assignment.StaffUserId,
            ParkingLotId = Guid.Empty,
            LotName = string.Empty,
            LotCode = string.Empty,
            Note = request?.Note ?? "Đã thu hồi phân công bãi trực",
            EffectiveTime = now
        };

        await _hubContext.Clients.Group($"staff_{assignment.StaffUserId}").StaffAssignmentChanged(notification);
        await _hubContext.Clients.All.StaffAssignmentChanged(notification);

        // Clients only check success; there is nothing to return
        return Ok(ApiResponse<object>.Ok(null!, "Đã thu hồi phân công bãi trực thành công."));
    }

    private async Task EnsureCanManageAsync(LotCaller caller, Guid lotId, CancellationToken cancellationToken)
    {
        if (!await _lotAccess.CanManageAsync(caller, lotId, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }
    }

    private static StaffAssignmentDto ToDto(StaffAssignment a) => new()
    {
        Id = a.Id,
        StaffUserId = a.StaffUserId,
        ParkingLotId = a.ParkingLotId,
        LotName = a.ParkingLot?.Name ?? string.Empty,
        LotCode = a.ParkingLot?.Code ?? string.Empty,
        AssignedFrom = a.AssignedFrom,
        AssignedTo = a.AssignedTo,
        IsActive = a.IsActive,
        AssignedBy = a.AssignedBy,
        Note = a.Note
    };

    /// <summary>
    /// Extracts the authenticated user's unique identifier from the current HttpContext claims.
    /// </summary>
    /// <returns>The user's Guid if authenticated, otherwise null.</returns>
    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var guid) ? guid : null;
    }
}

/// <summary>
/// Lots the caller works at. The caller's own id, role and access level are in the token; slot counts come from the
/// lot API (counting them here cost two queries per lot).
/// </summary>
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
