using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Grpc;

/// <summary>Result of assigning and holding a penalty-zone slot for a wrong-slot vehicle.</summary>
/// <param name="Success">Whether a penalty slot was found and held.</param>
/// <param name="Message">Vietnamese status or error message.</param>
/// <param name="MisplacedSlotId">Identifier of the slot where the vehicle was wrongly parked.</param>
/// <param name="MisplacedSlotCode">Code of the slot where the vehicle was wrongly parked.</param>
/// <param name="TargetPenaltySlotId">Identifier of the held penalty-zone slot.</param>
/// <param name="TargetPenaltySlotCode">Code of the held penalty-zone slot.</param>
/// <param name="ChangedSlot">Updated DTO for real-time SignalR broadcast.</param>
public sealed record AssignPenaltySlotGrpcResult(
    bool Success,
    string Message,
    Guid? MisplacedSlotId = null,
    string? MisplacedSlotCode = null,
    Guid? TargetPenaltySlotId = null,
    string? TargetPenaltySlotCode = null,
    ParkingSlotDto? ChangedSlot = null);

/// <summary>Validates a misplaced slot and holds an available penalty-zone slot for relocation.</summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="MisplacedSlotCode">Slot code where the vehicle was found parked.</param>
/// <param name="LicensePlate">License plate of the wrong-slot vehicle.</param>
public sealed record AssignPenaltySlotForGrpcCommand(
    Guid ParkingLotId,
    string MisplacedSlotCode,
    string LicensePlate) : IRequest<AssignPenaltySlotGrpcResult>;

/// <summary>Handles <see cref="AssignPenaltySlotForGrpcCommand"/>.</summary>
public sealed class AssignPenaltySlotForGrpcHandler
    : IRequestHandler<AssignPenaltySlotForGrpcCommand, AssignPenaltySlotGrpcResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>Initializes a new instance of <see cref="AssignPenaltySlotForGrpcHandler"/>.</summary>
    public AssignPenaltySlotForGrpcHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    /// <summary>
    /// Validates the misplaced slot and places an internal penalty hold on an available penalty-zone slot.
    /// </summary>
    /// <param name="request">Lot, misplaced slot code, and license plate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result containing the misplaced slot and the assigned penalty slot.</returns>
    public async Task<AssignPenaltySlotGrpcResult> Handle(
        AssignPenaltySlotForGrpcCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ParkingLotId == Guid.Empty || string.IsNullOrWhiteSpace(request.MisplacedSlotCode))
        {
            return new AssignPenaltySlotGrpcResult(false, "Thiếu thông tin bãi đỗ hoặc mã ô đỗ.");
        }

        var normalizedCode = request.MisplacedSlotCode.Trim().ToUpperInvariant();
        var lotSlots = (await _slotRepository.GetSlotsByLotAsync(request.ParkingLotId, cancellationToken)).ToList();

        var misplacedSlot = lotSlots.FirstOrDefault(s =>
            s.IsActive && s.SlotCode.Equals(normalizedCode, StringComparison.OrdinalIgnoreCase));

        if (misplacedSlot == null)
        {
            return new AssignPenaltySlotGrpcResult(false, $"Không tìm thấy ô đỗ {normalizedCode} trong bãi.");
        }

        if (misplacedSlot.IsEffectivePenaltySlot)
        {
            return new AssignPenaltySlotGrpcResult(false, $"Ô {normalizedCode} đã thuộc khu vực/ô phạt.");
        }

        var penaltyCandidate = lotSlots
            .Where(s => s.IsActive
                        && s.IsEffectivePenaltySlot
                        && s.Status == SlotStatus.Available
                        && (s.Floor == null || s.Floor.Status != FloorStatus.Maintenance))
            .OrderBy(s => s.SlotCode, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (penaltyCandidate == null)
        {
            return new AssignPenaltySlotGrpcResult(false, "Không còn ô trống trong khu vực phạt của bãi này.");
        }

        var trackedPenaltySlot = await _slotRepository.GetByIdAsync(penaltyCandidate.Id, cancellationToken);
        if (trackedPenaltySlot == null || trackedPenaltySlot.Status != SlotStatus.Available)
        {
            return new AssignPenaltySlotGrpcResult(false, "Ô khu vực phạt vừa được sử dụng, vui lòng thử lại.");
        }

        var previousStatus = trackedPenaltySlot.Status;
        trackedPenaltySlot.HoldForPenalty(request.LicensePlate);

        await _slotRepository.UpdateAsync(trackedPenaltySlot, cancellationToken);
        await _slotRepository.AddStatusHistoryAsync(
            SlotStatusHistory.Create(
                trackedPenaltySlot.Id,
                previousStatus,
                trackedPenaltySlot.Status,
                $"Tạm giữ ô phạt cho xe đậu sai tại {normalizedCode}",
                "SessionService",
                request.LicensePlate.Trim()),
            cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = ParkingSlotDto.From(trackedPenaltySlot, includePlate: true);
        if (_notifier != null)
        {
            await _notifier.NotifySlotStatusChangedAsync(dto, cancellationToken);
        }

        return new AssignPenaltySlotGrpcResult(
            true,
            $"Đã chỉ định ô phạt {trackedPenaltySlot.SlotCode}.",
            misplacedSlot.Id,
            misplacedSlot.SlotCode,
            trackedPenaltySlot.Id,
            trackedPenaltySlot.SlotCode,
            dto);
    }
}

/// <summary>Result of completing a vehicle relocation into its assigned penalty-zone slot.</summary>
/// <param name="Success">Whether the relocation completed or was already idempotently applied.</param>
/// <param name="Message">Vietnamese status or error message.</param>
public sealed record CompleteRelocationGrpcResult(bool Success, string Message);

/// <summary>Completes relocation: occupies the penalty slot and releases the original slot if still held by the vehicle.</summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="OriginalSlotId">Original slot identifier assigned to the session.</param>
/// <param name="TargetPenaltySlotId">Penalty-zone slot identifier.</param>
/// <param name="MisplacedSlotId">Slot identifier where the vehicle was wrongly parked.</param>
/// <param name="LicensePlate">Vehicle license plate.</param>
/// <param name="SessionId">Parking session identifier.</param>
public sealed record CompleteRelocationForGrpcCommand(
    Guid ParkingLotId,
    Guid OriginalSlotId,
    Guid TargetPenaltySlotId,
    Guid MisplacedSlotId,
    string LicensePlate,
    Guid SessionId) : IRequest<CompleteRelocationGrpcResult>;

/// <summary>Handles <see cref="CompleteRelocationForGrpcCommand"/>.</summary>
public sealed class CompleteRelocationForGrpcHandler
    : IRequestHandler<CompleteRelocationForGrpcCommand, CompleteRelocationGrpcResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>Initializes a new instance of <see cref="CompleteRelocationForGrpcHandler"/>.</summary>
    public CompleteRelocationForGrpcHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    /// <summary>
    /// Marks the penalty slot as occupied and releases the original slot when still occupied by the same plate.
    /// Idempotent when the penalty slot is already occupied by the same plate.
    /// </summary>
    /// <param name="request">Relocation identifiers and plate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result indicating success or failure.</returns>
    public async Task<CompleteRelocationGrpcResult> Handle(
        CompleteRelocationForGrpcCommand request,
        CancellationToken cancellationToken)
    {
        var penaltySlot = await _slotRepository.GetByIdAsync(request.TargetPenaltySlotId, cancellationToken);
        if (penaltySlot == null || penaltySlot.ParkingLotId != request.ParkingLotId)
        {
            return new CompleteRelocationGrpcResult(false, "Không tìm thấy ô phạt được chỉ định.");
        }

        var normalizedPlate = NormalizePlate(request.LicensePlate);

        // Idempotency: if a previous retry already occupied the penalty slot for this plate, succeed cleanly.
        if (penaltySlot.Status == SlotStatus.Occupied &&
            NormalizePlate(penaltySlot.CurrentPlateNumber) == normalizedPlate)
        {
            return new CompleteRelocationGrpcResult(true, $"Xe đã được di dời vào ô phạt {penaltySlot.SlotCode}.");
        }

        if (penaltySlot.Status != SlotStatus.Reserved && penaltySlot.Status != SlotStatus.Available)
        {
            return new CompleteRelocationGrpcResult(false, $"Ô phạt {penaltySlot.SlotCode} hiện không khả dụng.");
        }

        var changedDtos = new List<ParkingSlotDto>();

        var prevPenaltyStatus = penaltySlot.Status;
        penaltySlot.OccupyForPenalty(request.LicensePlate);
        await _slotRepository.UpdateAsync(penaltySlot, cancellationToken);
        await _slotRepository.AddStatusHistoryAsync(
            SlotStatusHistory.Create(
                penaltySlot.Id,
                prevPenaltyStatus,
                penaltySlot.Status,
                $"Di dời xe vào ô phạt (Phiên {request.SessionId})",
                "SessionService",
                request.LicensePlate.Trim()),
            cancellationToken);
        changedDtos.Add(ParkingSlotDto.From(penaltySlot, includePlate: true));

        // Release the original slot only when it is still occupied by this vehicle (never clobber another car or a Booking hold).
        if (request.OriginalSlotId != Guid.Empty && request.OriginalSlotId != penaltySlot.Id)
        {
            var originalSlot = await _slotRepository.GetByIdAsync(request.OriginalSlotId, cancellationToken);
            if (originalSlot != null &&
                originalSlot.ParkingLotId == request.ParkingLotId &&
                originalSlot.Status == SlotStatus.Occupied &&
                (string.IsNullOrWhiteSpace(originalSlot.CurrentPlateNumber) ||
                 NormalizePlate(originalSlot.CurrentPlateNumber) == normalizedPlate))
            {
                var prevOriginalStatus = originalSlot.Status;
                originalSlot.MarkAsAvailable();
                await _slotRepository.UpdateAsync(originalSlot, cancellationToken);
                await _slotRepository.AddStatusHistoryAsync(
                    SlotStatusHistory.Create(
                        originalSlot.Id,
                        prevOriginalStatus,
                        originalSlot.Status,
                        $"Giải phóng ô gốc sau khi di dời xe sang ô phạt {penaltySlot.SlotCode}",
                        "SessionService",
                        request.LicensePlate.Trim()),
                    cancellationToken);
                changedDtos.Add(ParkingSlotDto.From(originalSlot, includePlate: true));
            }
        }

        // For misplacedSlot: only trust local ParkingSlot state (never query Booking).
        // If it was mistakenly marked Occupied by the same plate, release it; if Reserved by a Booking, keep Reserved.
        if (request.MisplacedSlotId != Guid.Empty &&
            request.MisplacedSlotId != penaltySlot.Id &&
            request.MisplacedSlotId != request.OriginalSlotId)
        {
            var misplacedSlot = await _slotRepository.GetByIdAsync(request.MisplacedSlotId, cancellationToken);
            if (misplacedSlot != null &&
                misplacedSlot.ParkingLotId == request.ParkingLotId &&
                misplacedSlot.Status == SlotStatus.Occupied &&
                NormalizePlate(misplacedSlot.CurrentPlateNumber) == normalizedPlate)
            {
                var prevMisplacedStatus = misplacedSlot.Status;
                misplacedSlot.MarkAsAvailable();
                await _slotRepository.UpdateAsync(misplacedSlot, cancellationToken);
                await _slotRepository.AddStatusHistoryAsync(
                    SlotStatusHistory.Create(
                        misplacedSlot.Id,
                        prevMisplacedStatus,
                        misplacedSlot.Status,
                        "Giải phóng ô bị đậu nhầm sau khi di dời xe",
                        "SessionService",
                        request.LicensePlate.Trim()),
                    cancellationToken);
                changedDtos.Add(ParkingSlotDto.From(misplacedSlot, includePlate: true));
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (_notifier != null)
        {
            foreach (var dto in changedDtos)
            {
                await _notifier.NotifySlotStatusChangedAsync(dto, cancellationToken);
            }
        }

        return new CompleteRelocationGrpcResult(true, $"Đã di dời xe vào ô phạt {penaltySlot.SlotCode}.");
    }

    private static string NormalizePlate(string? plate) =>
        string.IsNullOrWhiteSpace(plate)
            ? string.Empty
            : new string(plate.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}

/// <summary>Result of releasing an internal penalty hold on a slot.</summary>
/// <param name="Success">Whether the operation succeeded.</param>
/// <param name="Message">Vietnamese status message.</param>
public sealed record ReleasePenaltyHoldGrpcResult(bool Success, string Message);

/// <summary>Releases an internal penalty hold when a wrong-slot report is cancelled or compensated.</summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="TargetPenaltySlotId">Penalty-zone slot identifier.</param>
public sealed record ReleasePenaltyHoldForGrpcCommand(
    Guid ParkingLotId,
    Guid TargetPenaltySlotId) : IRequest<ReleasePenaltyHoldGrpcResult>;

/// <summary>Handles <see cref="ReleasePenaltyHoldForGrpcCommand"/>.</summary>
public sealed class ReleasePenaltyHoldForGrpcHandler
    : IRequestHandler<ReleasePenaltyHoldForGrpcCommand, ReleasePenaltyHoldGrpcResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>Initializes a new instance of <see cref="ReleasePenaltyHoldForGrpcHandler"/>.</summary>
    public ReleasePenaltyHoldForGrpcHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    /// <summary>
    /// Releases the internal penalty hold back to <see cref="SlotStatus.Available"/> if still held for penalty.
    /// </summary>
    /// <param name="request">Lot and penalty slot identifiers.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result indicating whether the hold was released.</returns>
    public async Task<ReleasePenaltyHoldGrpcResult> Handle(
        ReleasePenaltyHoldForGrpcCommand request,
        CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.GetByIdAsync(request.TargetPenaltySlotId, cancellationToken);
        if (slot == null || slot.ParkingLotId != request.ParkingLotId)
        {
            return new ReleasePenaltyHoldGrpcResult(true, "Ô phạt không tồn tại hoặc đã được giải phóng.");
        }

        var prevStatus = slot.Status;
        if (!slot.ReleasePenaltyHold())
        {
            return new ReleasePenaltyHoldGrpcResult(true, "Ô phạt không còn ở trạng thái tạm giữ.");
        }

        await _slotRepository.UpdateAsync(slot, cancellationToken);
        await _slotRepository.AddStatusHistoryAsync(
            SlotStatusHistory.Create(slot.Id, prevStatus, slot.Status, "Hủy tạm giữ ô phạt", "SessionService"),
            cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (_notifier != null)
        {
            await _notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(slot, includePlate: true), cancellationToken);
        }

        return new ReleasePenaltyHoldGrpcResult(true, $"Đã giải phóng ô phạt {slot.SlotCode}.");
    }
}
