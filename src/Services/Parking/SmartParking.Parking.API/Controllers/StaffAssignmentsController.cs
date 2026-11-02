using SmartParking.Shared.Contracts.Responses;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using NotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.API.Controllers;

[ApiController]
[Route("api/v1/staff-assignments")]
public class StaffAssignmentsController : ApiControllerBase
{
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;

    public StaffAssignmentsController(
        IStaffAssignmentRepository assignmentRepository,
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        IHubContext<ParkingHub, IParkingHubClient> hubContext)
    {
        _assignmentRepository = assignmentRepository;
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _hubContext = hubContext;
    }

    /// <summary>
    /// Retrieves parking lots assigned to the current authenticated staff member.
    /// If the requester is an Admin or Manager, returns all active parking lots with full access flag set.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing an ApiResponse with the assigned parking lot details.</returns>
    [HttpGet("my-lots")]
    [Authorize]
    public async Task<IActionResult> GetMyAssignedLots(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        var role = GetCurrentUserRole();

        if (!userId.HasValue || userId.Value == Guid.Empty)
        {

            throw new UnauthorizedException("Không xác định được danh tính nhân viên.");

        }

        var isAdminOrManager = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase);

        if (isAdminOrManager)
        {
            var allLots = await _lotRepository.GetAllAsync(cancellationToken);
            var lotItems = new List<AssignedLotItemDto>();

            foreach (var lot in allLots.Where(l => l.IsActive))
            {
                var total = await _slotRepository.CountByLotAsync(lot.Id, cancellationToken);
                var avail = await _slotRepository.GetCountByStatusAsync(lot.Id, SlotStatus.Available, cancellationToken);

                lotItems.Add(new AssignedLotItemDto
                {
                    LotId = lot.Id,
                    LotName = lot.Name,
                    LotCode = lot.Code,
                    LotAddress = lot.Address,
                    TotalCapacity = total > 0 ? total : lot.TotalCapacity,
                    AvailableSlots = avail,
                    AssignedFrom = DateTimeOffset.UtcNow,
                    IsActive = true
                });
            }

            return Ok(ApiResponse<StaffMyLotsResponse>.Ok(new StaffMyLotsResponse
            {
                StaffUserId = userId.Value,
                Role = role ?? "Admin",
                IsFullAccess = true,
                AssignedLots = lotItems
            }));
        }

        var assignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(userId.Value, cancellationToken);
        var staffLotItems = new List<AssignedLotItemDto>();

        foreach (var a in assignments)
        {
            var lot = a.ParkingLot;
            if (lot == null) continue;

            var total = await _slotRepository.CountByLotAsync(lot.Id, cancellationToken);
            var avail = await _slotRepository.GetCountByStatusAsync(lot.Id, SlotStatus.Available, cancellationToken);

            staffLotItems.Add(new AssignedLotItemDto
            {
                LotId = lot.Id,
                LotName = lot.Name,
                LotCode = lot.Code,
                LotAddress = lot.Address,
                TotalCapacity = total > 0 ? total : lot.TotalCapacity,
                AvailableSlots = avail,
                AssignedFrom = a.AssignedFrom,
                IsActive = a.IsActive,
                Note = a.Note
            });
        }

        return Ok(ApiResponse<StaffMyLotsResponse>.Ok(new StaffMyLotsResponse
        {
            StaffUserId = userId.Value,
            Role = role ?? "Staff",
            IsFullAccess = false,
            AssignedLots = staffLotItems
        }));
    }

    /// <summary>
    /// Retrieves a filtered list of staff assignments for administrators and managers.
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
        var assignments = await _assignmentRepository.GetAllAssignmentsAsync(parkingLotId, staffUserId, activeOnly, cancellationToken);
        var dtos = assignments.Select(a => new StaffAssignmentDto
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
        }).ToList();

        return Ok(ApiResponse<List<StaffAssignmentDto>>.Ok(dtos));
    }

    /// <summary>
    /// Assigns a staff member to an operational parking lot and broadcasts a real-time SignalR notification.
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

        var existingActive = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken);
        if (existingActive.Any(a => a.ParkingLotId == request.ParkingLotId))
        {

            throw new ConflictException("Nhân viên đã được phân công trực tại bãi đỗ này.", ErrorCodes.StaffAlreadyAssigned);

        }

        var adminId = GetCurrentUserId();
        var assignment = StaffAssignment.Create(request.StaffUserId, request.ParkingLotId, adminId, request.Note);
        await _assignmentRepository.AddAsync(assignment, cancellationToken);

        // Phát sự kiện SignalR tới nhân viên
        var notification = new StaffAssignmentNotificationDto
        {
            StaffUserId = request.StaffUserId,
            ParkingLotId = lot.Id,
            LotName = lot.Name,
            LotCode = lot.Code,
            Note = request.Note,
            EffectiveTime = assignment.AssignedFrom
        };

        await _hubContext.Clients.Group($"staff_{request.StaffUserId}").StaffAssignmentChanged(notification);
        await _hubContext.Clients.All.StaffAssignmentChanged(notification);

        return Ok(ApiResponse<StaffAssignmentDto>.Ok(new StaffAssignmentDto
        {
            Id = assignment.Id,
            StaffUserId = assignment.StaffUserId,
            ParkingLotId = assignment.ParkingLotId,
            LotName = lot.Name,
            LotCode = lot.Code,
            AssignedFrom = assignment.AssignedFrom,
            IsActive = assignment.IsActive,
            AssignedBy = assignment.AssignedBy,
            Note = assignment.Note
        }, "Phân công nhân viên thành công."));
    }

    /// <summary>
    /// Transfers a staff member from their current parking lot to a target lot in real time.
    /// Deactivates previous active assignments and pushes SignalR live updates to connected clients.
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

        var adminId = GetCurrentUserId();
        var now = DateTimeOffset.UtcNow;

        // 1. Đóng toàn bộ các phân công đang active trước đó của nhân viên này
        var currentAssignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken);
        foreach (var prev in currentAssignments)
        {
            prev.Deactivate(now, $"Điều chuyển sang bãi {targetLot.Name}");
            await _assignmentRepository.UpdateAsync(prev, cancellationToken);
        }

        // 2. Tạo phân công mới tại bãi đích
        var newAssignment = StaffAssignment.Create(request.StaffUserId, request.TargetLotId, adminId, request.Note, now);
        await _assignmentRepository.AddAsync(newAssignment, cancellationToken);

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

        return Ok(ApiResponse<StaffAssignmentDto>.Ok(new StaffAssignmentDto
        {
            Id = newAssignment.Id,
            StaffUserId = newAssignment.StaffUserId,
            ParkingLotId = newAssignment.ParkingLotId,
            LotName = targetLot.Name,
            LotCode = targetLot.Code,
            AssignedFrom = newAssignment.AssignedFrom,
            IsActive = newAssignment.IsActive,
            AssignedBy = newAssignment.AssignedBy,
            Note = newAssignment.Note
        }, $"Đã điều chuyển nhân viên sang bãi '{targetLot.Name}' thành công."));
    }

    /// <summary>
    /// Revokes an active staff assignment, transitioning the staff member to unassigned status and notifying via SignalR.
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

        return Ok(ApiResponse<bool>.Ok(true, "Đã thu hồi phân công bãi trực thành công."));
    }

    /// <summary>
    /// Extracts the authenticated user's unique identifier from the current HttpContext claims.
    /// </summary>
    /// <returns>The user's Guid if authenticated, otherwise null.</returns>
    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var guid) ? guid : null;
    }

    /// <summary>
    /// Extracts the role claim of the current authenticated user.
    /// </summary>
    /// <returns>The role string if present, otherwise null.</returns>
    private string? GetCurrentUserRole()
    {
        return User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role");
    }
}

public class StaffMyLotsResponse
{
    public Guid StaffUserId { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool IsFullAccess { get; set; }
    public List<AssignedLotItemDto> AssignedLots { get; set; } = new();
}

public class AssignedLotItemDto
{
    public Guid LotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string LotCode { get; set; } = string.Empty;
    public string LotAddress { get; set; } = string.Empty;
    public int TotalCapacity { get; set; }
    public int AvailableSlots { get; set; }
    public DateTimeOffset AssignedFrom { get; set; }
    public bool IsActive { get; set; }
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
