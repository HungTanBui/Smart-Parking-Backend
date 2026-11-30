using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Errors;
using NotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Parking.Application.Features.Staff;

public sealed record AssignedLotItem(
    Guid LotId,
    string LotName,
    string LotCode,
    string LotAddress,
    string? Note = null);

public sealed record StaffAssignmentItem(
    Guid Id,
    Guid StaffUserId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    DateTimeOffset AssignedFrom,
    DateTimeOffset? AssignedTo,
    bool IsActive,
    Guid? AssignedBy,
    string? Note)
{
    public static StaffAssignmentItem FromEntity(StaffAssignment a) => new(
        a.Id,
        a.StaffUserId,
        a.ParkingLotId,
        a.ParkingLot?.Name ?? string.Empty,
        a.ParkingLot?.Code ?? string.Empty,
        a.AssignedFrom,
        a.AssignedTo,
        a.IsActive,
        a.AssignedBy,
        a.Note);
}

public sealed record GetMyAssignedLotsQuery(Guid UserId, bool IsAdmin, bool IsManager) : IRequest<List<AssignedLotItem>>;

public sealed record GetStaffAssignmentsQuery(
    LotCaller Caller,
    Guid? ParkingLotId,
    Guid? StaffUserId,
    bool? ActiveOnly) : IRequest<List<StaffAssignmentItem>>;

public sealed record AssignStaffCommand(
    LotCaller Caller,
    Guid StaffUserId,
    Guid ParkingLotId,
    string? Note) : IRequest<StaffAssignmentItem>;

public sealed record TransferStaffCommand(
    LotCaller Caller,
    Guid StaffUserId,
    Guid TargetLotId,
    string? Note) : IRequest<StaffAssignmentItem>;

public sealed record RevokeStaffAssignmentCommand(
    LotCaller Caller,
    Guid AssignmentId,
    string? Note) : IRequest<RevokedStaffAssignmentResult>;

public sealed record RevokedStaffAssignmentResult(
    Guid StaffUserId,
    string Note,
    DateTimeOffset EffectiveTime);

public sealed class GetMyAssignedLotsHandler : IRequestHandler<GetMyAssignedLotsQuery, List<AssignedLotItem>>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignmentRepository;

    public GetMyAssignedLotsHandler(
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignmentRepository)
    {
        _lotRepository = lotRepository;
        _assignmentRepository = assignmentRepository;
    }

    public async Task<List<AssignedLotItem>> Handle(GetMyAssignedLotsQuery request, CancellationToken cancellationToken)
    {
        if (request.IsAdmin || request.IsManager)
        {
            var allLots = await _lotRepository.GetAllAsync(cancellationToken);
            return allLots
                .Where(l => l.IsActive && (request.IsAdmin || l.ManagerId == request.UserId))
                .Select(lot => new AssignedLotItem(lot.Id, lot.Name, lot.Code, lot.Address))
                .ToList();
        }

        var assignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.UserId, cancellationToken);
        var staffLotItems = new List<AssignedLotItem>();
        foreach (var a in assignments)
        {
            var lot = a.ParkingLot;
            if (lot == null) continue;
            staffLotItems.Add(new AssignedLotItem(lot.Id, lot.Name, lot.Code, lot.Address, a.Note));
        }

        return staffLotItems;
    }
}

public sealed class GetStaffAssignmentsHandler : IRequestHandler<GetStaffAssignmentsQuery, List<StaffAssignmentItem>>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly LotAccess _lotAccess;

    public GetStaffAssignmentsHandler(
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignmentRepository,
        LotAccess lotAccess)
    {
        _lotRepository = lotRepository;
        _assignmentRepository = assignmentRepository;
        _lotAccess = lotAccess;
    }

    public async Task<List<StaffAssignmentItem>> Handle(GetStaffAssignmentsQuery request, CancellationToken cancellationToken)
    {
        HashSet<Guid>? visibleLots = null;
        if (!request.Caller.IsAdmin)
        {
            if (request.ParkingLotId.HasValue && request.ParkingLotId.Value != Guid.Empty)
            {
                if (!await _lotAccess.CanManageAsync(request.Caller, request.ParkingLotId.Value, cancellationToken))
                {
                    throw new ForbiddenException(ParkingLotMessages.Forbidden);
                }
            }
            else
            {
                visibleLots = (await _lotRepository.GetAllAsync(cancellationToken))
                    .Where(l => l.ManagerId == request.Caller.UserId)
                    .Select(l => l.Id)
                    .ToHashSet();
            }
        }

        var assignments = await _assignmentRepository.GetAllAssignmentsAsync(
            request.ParkingLotId, request.StaffUserId, request.ActiveOnly, cancellationToken);

        return assignments
            .Where(a => visibleLots == null || visibleLots.Contains(a.ParkingLotId))
            .Select(StaffAssignmentItem.FromEntity)
            .ToList();
    }
}

public sealed class AssignStaffHandler : IRequestHandler<AssignStaffCommand, StaffAssignmentItem>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly LotAccess _lotAccess;
    private readonly ISender _sender;
    private readonly ILotStatusChangedNotifier? _notifier;

    public AssignStaffHandler(
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignmentRepository,
        LotAccess lotAccess,
        ISender sender,
        ILotStatusChangedNotifier? notifier = null)
    {
        _lotRepository = lotRepository;
        _assignmentRepository = assignmentRepository;
        _lotAccess = lotAccess;
        _sender = sender;
        _notifier = notifier;
    }

    /// <summary>
    /// Assigns a staff member to a parking lot after validating eligibility and manager permissions.
    /// </summary>
    /// <param name="request">Staff assignment command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active staff assignment item.</returns>
    public async Task<StaffAssignmentItem> Handle(AssignStaffCommand request, CancellationToken cancellationToken)
    {
        if (request.StaffUserId == Guid.Empty || request.ParkingLotId == Guid.Empty)
        {
            throw new BusinessRuleException("StaffUserId và ParkingLotId không được để trống.", ErrorCodes.CODE_VALIDATION_FAILED);
        }

        var lot = await _lotRepository.GetByIdAsync(request.ParkingLotId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.CODE_NOT_FOUND, "parkingLotId", "Không tìm thấy bãi đỗ xe mục tiêu.");

        if (!await _lotAccess.CanManageAsync(request.Caller, lot.Id, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        await _sender.Send(
            new AssignLotStaffCommand(lot.Id, request.StaffUserId, request.Note, request.Caller.UserId, NotifyStaffOnly: false),
            cancellationToken);
        var assignment = (await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken))
            .First(a => a.ParkingLotId == lot.Id);

        assignment.SetParkingLot(lot);
        var item = StaffAssignmentItem.FromEntity(assignment);
        if (_notifier != null)
        {
            await _notifier.NotifyStaffAssignmentChangedAsync(
                new StaffAssignmentChangedNotice(
                    item.StaffUserId,
                    item.ParkingLotId,
                    item.LotName,
                    item.LotCode,
                    item.Note,
                    item.AssignedFrom),
                broadcastToAll: true,
                cancellationToken);
        }

        return item;
    }
}

public sealed class TransferStaffHandler : IRequestHandler<TransferStaffCommand, StaffAssignmentItem>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly LotAccess _lotAccess;
    private readonly IStaffAssignmentWriter _writer;
    private readonly IStaffDirectory _directory;
    private readonly ILotStatusChangedNotifier? _notifier;

    public TransferStaffHandler(
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository assignmentRepository,
        LotAccess lotAccess,
        IStaffAssignmentWriter writer,
        IStaffDirectory directory,
        ILotStatusChangedNotifier? notifier = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lotRepository = lotRepository;
        _assignmentRepository = assignmentRepository;
        _lotAccess = lotAccess;
        _writer = writer;
        _directory = directory;
        _notifier = notifier;
    }

    /// <summary>
    /// Transfers a staff member from their current active lots to a target parking lot.
    /// </summary>
    /// <param name="request">Staff transfer command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new staff assignment item.</returns>
    public async Task<StaffAssignmentItem> Handle(TransferStaffCommand request, CancellationToken cancellationToken)
    {
        if (request.StaffUserId == Guid.Empty || request.TargetLotId == Guid.Empty)
        {
            throw new BusinessRuleException("StaffUserId và TargetLotId không được để trống.", ErrorCodes.CODE_VALIDATION_FAILED);
        }

        var targetLot = await _lotRepository.GetByIdAsync(request.TargetLotId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.CODE_NOT_FOUND, "parkingLotId", "Không tìm thấy bãi đỗ xe mục tiêu.");

        if (!await _lotAccess.CanManageAsync(request.Caller, targetLot.Id, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        var currentAssignments = await _assignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken);
        foreach (var sourceLotId in currentAssignments.Select(a => a.ParkingLotId).Distinct())
        {
            if (!await _lotAccess.CanManageAsync(request.Caller, sourceLotId, cancellationToken))
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }
        }

        await LotStaffEligibility.EnsureAssignableAsync(_directory, request.StaffUserId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note;
        var newAssignment = StaffAssignment.Create(request.StaffUserId, request.TargetLotId, request.Caller.UserId, note, now);
        var moved = await _writer.TryTransferAsync(
            currentAssignments.Select(a => a.Id).ToList(), newAssignment, $"Điều chuyển sang bãi {targetLot.Name}", cancellationToken);
        if (!moved)
        {
            throw new ConflictException(ManagerStaffMessages.AlreadyAssigned, ErrorCodes.CODE_STAFF_ALREADY_ASSIGNED);
        }

        newAssignment.SetParkingLot(targetLot);
        // shortcut: the writer commits in its own transaction, so the audit row follows it (best-effort).
        if (_auditTrail != null)
            await _auditTrail.WriteNowAsync(new AuditEntry(AuditModules.Parking, AuditActions.StaffTransfer, "StaffAssignment", newAssignment.Id.ToString())
            {
                LotId = request.TargetLotId,
                After = new { staffUserId = request.StaffUserId, lotId = request.TargetLotId }
            }, cancellationToken);
        var item = StaffAssignmentItem.FromEntity(newAssignment);
        if (_notifier != null)
        {
            await _notifier.NotifyStaffAssignmentChangedAsync(
                new StaffAssignmentChangedNotice(
                    item.StaffUserId,
                    item.ParkingLotId,
                    item.LotName,
                    item.LotCode,
                    request.Note,
                    item.AssignedFrom),
                broadcastToAll: true,
                cancellationToken);
        }

        return item;
    }
}

public sealed class RevokeStaffAssignmentHandler : IRequestHandler<RevokeStaffAssignmentCommand, RevokedStaffAssignmentResult>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IStaffAssignmentRepository _assignmentRepository;
    private readonly LotAccess _lotAccess;
    private readonly ILotStatusChangedNotifier? _notifier;

    public RevokeStaffAssignmentHandler(
        IStaffAssignmentRepository assignmentRepository,
        LotAccess lotAccess,
        ILotStatusChangedNotifier? notifier = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _assignmentRepository = assignmentRepository;
        _lotAccess = lotAccess;
        _notifier = notifier;
    }

    /// <summary>
    /// Revokes an existing staff assignment after checking lot management permissions.
    /// </summary>
    /// <param name="request">Revocation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summary of the revoked assignment.</returns>
    public async Task<RevokedStaffAssignmentResult> Handle(RevokeStaffAssignmentCommand request, CancellationToken cancellationToken)
    {
        var assignment = await _assignmentRepository.GetByIdAsync(request.AssignmentId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.CODE_NOT_FOUND, "id", "Không tìm thấy thông tin phân công.");

        if (!await _lotAccess.CanManageAsync(request.Caller, assignment.ParkingLotId, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }

        var now = DateTimeOffset.UtcNow;
        var reason = request.Note ?? "Quản trị viên thu hồi phân công bãi trực";
        assignment.Deactivate(now, reason);
        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.StaffRevoke, "StaffAssignment", assignment.Id.ToString())
        {
            LotId = assignment.ParkingLotId,
            Reason = request.Note,
            Before = new { staffUserId = assignment.StaffUserId, active = true },
            After = new { active = false }
        });
        await _assignmentRepository.UpdateAsync(assignment, cancellationToken);

        var revoked = new RevokedStaffAssignmentResult(
            assignment.StaffUserId,
            request.Note ?? "Đã thu hồi phân công bãi trực",
            now);

        if (_notifier != null)
        {
            await _notifier.NotifyStaffAssignmentChangedAsync(
                new StaffAssignmentChangedNotice(
                    revoked.StaffUserId,
                    Guid.Empty,
                    string.Empty,
                    string.Empty,
                    revoked.Note,
                    revoked.EffectiveTime),
                broadcastToAll: true,
                cancellationToken);
        }

        return revoked;
    }
}

