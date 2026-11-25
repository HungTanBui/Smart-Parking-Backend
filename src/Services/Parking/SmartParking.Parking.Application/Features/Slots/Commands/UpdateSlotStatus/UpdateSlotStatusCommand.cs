using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;

/// <summary>
/// Changes a slot's status. <paramref name="Caller"/> is set for a person using PATCH /slots/{slotCode}/status: they
/// must be allowed to operate the slot's lot, cannot free a slot held by a live confirmed booking, and the history
/// records them. Internal callers (gRPC check-in/out, booking) leave it null and are trusted.
/// </summary>
/// <param name="SlotCode">Slot code, or slot id.</param>
/// <param name="NewStatus">Target status.</param>
/// <param name="PlateNumber">Plate of the car on the slot (Occupied / Reserved).</param>
/// <param name="Reason">Free-text reason kept in the history.</param>
/// <param name="LotId">Lot of the slot; required when the code exists in several lots.</param>
/// <param name="Caller">The signed-in person changing the slot by hand, or null for an internal caller.</param>
/// <param name="ExpectedCurrentPlate">Optional expected plate guard used by retryable check-out release so newer cars or holds are not evicted.</param>
public record UpdateSlotStatusCommand(
    string SlotCode,
    SlotStatus NewStatus,
    string? PlateNumber = null,
    string? Reason = null,
    Guid? LotId = null,
    LotCaller? Caller = null,
    string? ExpectedCurrentPlate = null
) : IRequest<ParkingSlotDto>;

/// <summary>
/// Handles updating the status of a parking slot (Available, Reserved, Occupied, Maintenance).
/// Uses Redis Distributed Locking and Optimistic Concurrency to prevent race conditions and double-booking.
/// </summary>
public class UpdateSlotStatusHandler : IRequestHandler<UpdateSlotStatusCommand, ParkingSlotDto>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly LotAccess _lotAccess;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDistributedLockService? _lockService;
    private readonly ILotStatusChangedNotifier? _notifier;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateSlotStatusHandler"/> class.
    /// </summary>
    /// <param name="slotRepository">Repository access for parking slots.</param>
    /// <param name="lotAccess">Per-lot permission checks for a manual change.</param>
    /// <param name="unitOfWork">Unit of work for transactional commits.</param>
    /// <param name="lockService">Optional distributed lock service for concurrency control.</param>
    /// <param name="notifier">Optional real-time notifier.</param>
    public UpdateSlotStatusHandler(
        IParkingSlotRepository slotRepository,
        LotAccess lotAccess,
        IUnitOfWork unitOfWork,
        IDistributedLockService? lockService = null,
        ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _lotAccess = lotAccess;
        _unitOfWork = unitOfWork;
        _lockService = lockService;
        _notifier = notifier;
    }

    /// <summary>
    /// Executes the parking slot status update, creates a status history entry, and commits changes within a transactional boundary.
    /// </summary>
    /// <param name="request">The update slot status command request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated parking slot DTO.</returns>
    public async Task<ParkingSlotDto> Handle(UpdateSlotStatusCommand request, CancellationToken cancellationToken)
    {
        ParkingSlot? slot;
        var isGuidIdentifier = Guid.TryParse(request.SlotCode, out var slotId);

        if (isGuidIdentifier)
        {
            slot = request.LotId.HasValue
                ? await _slotRepository.GetInLotAsync(request.LotId.Value, slotId, cancellationToken)
                : await _slotRepository.GetByIdAsync(slotId, cancellationToken);
        }
        else
        {
            // Slot codes are unique per lot: with lotId look in that lot; without it the code must exist in only one lot
            slot = request.LotId.HasValue
                ? await _slotRepository.GetByCodeInLotAsync(request.LotId.Value, request.SlotCode, cancellationToken)
                : await _slotRepository.GetByCodeAsync(request.SlotCode, cancellationToken);
        }

        if (slot == null)
        {
            throw new KeyNotFoundException(ParkingLotMessages.SlotNotFound);
        }

        if (!isGuidIdentifier && !request.LotId.HasValue && await _slotRepository.CountByCodeAsync(request.SlotCode, cancellationToken) > 1)
        {
            throw new ConflictException(string.Format(ParkingStructureMessages.SlotCodeAmbiguous, slot.SlotCode));
        }

        if (request.Caller != null)
        {
            if (!await _lotAccess.CanOperateAsync(request.Caller, slot.ParkingLotId, cancellationToken))
            {
                throw new ForbiddenException(ParkingLotMessages.Forbidden);
            }

            // Freeing the slot by hand would let someone else take a slot held by a booking reservation (N11)
            if (request.NewStatus == SlotStatus.Available &&
                slot.Status == SlotStatus.Reserved &&
                slot.ReservedByUserId.HasValue &&
                (slot.ReservedUntil == null || slot.ReservedUntil > DateTime.UtcNow))
            {
                throw new ConflictException(ParkingStructureMessages.SlotHasActiveReservation, ErrorCodes.CODE_SLOT_HAS_ACTIVE_RESERVATION);
            }
        }

        // Distributed Lock: acquire lock when reserving or occupying a slot to prevent double-booking
        IAsyncDisposable? lockHandle = null;
        if (_lockService != null && request.NewStatus is SlotStatus.Reserved or SlotStatus.Occupied)
        {
            var lockKey = $"lock:slot:{slot.Id}";
            lockHandle = await _lockService.TryAcquireLockAsync(lockKey, TimeSpan.FromSeconds(5));
            if (lockHandle == null)
            {
                throw new ConflictException(ParkingStructureMessages.SlotInUse, ErrorCodes.CODE_SLOT_ALREADY_RESERVED);
            }
        }

        try
        {
            // A floor under maintenance takes no new car or booking; cars already there can still leave
            if (slot.Floor?.Status == FloorStatus.Maintenance &&
                request.NewStatus is SlotStatus.Reserved or SlotStatus.Occupied &&
                !slot.IsInUse)
            {
                throw new ConflictException(string.Format(ParkingStructureMessages.FloorUnderMaintenance, slot.Floor.Name));
            }

            var now = DateTime.UtcNow;
            // Same car re-sent (sensor / retry) stays idempotent; only a different plate is a second car.
            if (request.NewStatus == SlotStatus.Occupied && slot.Status == SlotStatus.Occupied &&
                !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber) &&
                !string.IsNullOrWhiteSpace(request.PlateNumber) &&
                !SamePlate(slot.CurrentPlateNumber, request.PlateNumber))
            {
                throw new ConflictException("Ô đỗ đã có xe đang gửi. Vui lòng chọn ô đỗ khác.", "SLOT_OCCUPIED");
            }

            var hasActiveReservation = slot.ReservedByUserId.HasValue && slot.ReservedUntil > now;

            if (request.NewStatus == SlotStatus.Available && !string.IsNullOrWhiteSpace(request.ExpectedCurrentPlate))
            {
                if (slot.Status == SlotStatus.Available)
                {
                    return ParkingSlotDto.From(slot);
                }

                if (slot.Status == SlotStatus.Occupied &&
                    !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber) &&
                    !SamePlate(slot.CurrentPlateNumber, request.ExpectedCurrentPlate))
                {
                    return ParkingSlotDto.From(slot);
                }

                if (slot.Status == SlotStatus.Reserved &&
                    hasActiveReservation &&
                    !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber) &&
                    !SamePlate(slot.CurrentPlateNumber, request.ExpectedCurrentPlate))
                {
                    return ParkingSlotDto.From(slot);
                }
            }

            // STF-03: a vehicle other than the booked one must not take a slot held by a live booking.
            // shortcut: a hold without a stored plate cannot be checked, so it is allowed; HoldSlot always stores the plate.
            if (request.NewStatus == SlotStatus.Occupied &&
                slot.Status == SlotStatus.Reserved &&
                hasActiveReservation &&
                !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber) &&
                !SamePlate(slot.CurrentPlateNumber, request.PlateNumber))
            {
                throw new ConflictException(ParkingStructureMessages.SlotReservedForAnotherPlate, ErrorCodes.CODE_SLOT_ALREADY_RESERVED);
            }

            var oldStatus = slot.Status;

            // Safety Switch Auto-Release (OR-LOT-05):
            // When a vehicle exits and the slot is released to Available, check if PendingStatus is armed.
            if (request.NewStatus == SlotStatus.Available && slot.PendingStatus.HasValue)
            {
                var finalStatus = slot.PendingStatus.Value;
                slot.UpdateStatus(finalStatus, null, null, null);

                var safetySwitchHistory = SlotStatusHistory.Create(
                    slot.Id,
                    oldStatus,
                    finalStatus,
                    request.Reason ?? $"SafetySwitch auto-transition to {finalStatus}",
                    "SafetySwitch",
                    request.PlateNumber
                );
                slot.StatusHistories.Add(safetySwitchHistory);
                await _slotRepository.AddStatusHistoryAsync(safetySwitchHistory, cancellationToken);
            }
            else if (slot.IsInUse && request.NewStatus is SlotStatus.Maintenance or SlotStatus.Unavailable)
            {
                // Safety Switch Arming: if Occupied/Reserved and targeted for Maintenance/Unavailable, queue PendingStatus
                slot.SetPendingStatus(request.NewStatus);
            }
            else
            {
                // STF-03: freeing a slot whose booking window is still running hands it back to the booking, not to walk-ins.
                var keepReserved = request.NewStatus == SlotStatus.Available && hasActiveReservation;
                var finalStatus = keepReserved ? SlotStatus.Reserved : request.NewStatus;
                if (keepReserved)
                {
                    slot.UpdateStatus(SlotStatus.Reserved, slot.CurrentPlateNumber, slot.ReservedByUserId, slot.ReservedUntil, slot.ReservedByReservationId);
                }
                else
                {
                    slot.UpdateStatus(request.NewStatus, request.PlateNumber);
                }

                var history = SlotStatusHistory.Create(
                    slot.Id,
                    oldStatus,
                    finalStatus,
                    request.Reason,
                    request.Caller?.UserId.ToString() ?? "System/Sensor",
                    request.PlateNumber
                );
                slot.StatusHistories.Add(history);
                await _slotRepository.AddStatusHistoryAsync(history, cancellationToken);
            }

            await _slotRepository.UpdateAsync(slot, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            // Public view: every caller broadcasts the result over SignalR, whose groups anyone can join
            var dto = ParkingSlotDto.From(slot);
            if (_notifier != null)
            {
                await _notifier.NotifySlotStatusChangedAsync(dto, cancellationToken);
            }

            return dto;
        }
        finally
        {
            if (lockHandle != null)
            {
                await lockHandle.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Compares two plates ignoring case and separators ("51H-123.45" equals "51h12345").
    /// </summary>
    /// <param name="reserved">Plate stored on the reservation.</param>
    /// <param name="incoming">Plate of the arriving vehicle.</param>
    /// <returns>True when both reduce to the same letters and digits.</returns>
    private static bool SamePlate(string reserved, string? incoming)
    {
        static string Key(string? v) => new((v ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return Key(reserved) == Key(incoming);
    }
}
