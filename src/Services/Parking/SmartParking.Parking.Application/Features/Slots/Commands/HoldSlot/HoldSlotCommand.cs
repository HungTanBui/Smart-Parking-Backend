using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Commands.HoldSlot;

/// <summary>
/// Command to hold a parking slot for 15 minutes for a customer (US-4.1 & US-4.2).
/// </summary>
public record HoldSlotCommand(
    string SlotCode,
    Guid? LotId,
    Guid UserId,
    string? PlateNumber = null
) : IRequest<ParkingSlotDto>;

/// <summary>
/// Handles the customer hold-slot command with Redis Distributed Lock and DB Optimistic Concurrency protection.
/// </summary>
public class HoldSlotHandler : IRequestHandler<HoldSlotCommand, ParkingSlotDto>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDistributedLockService? _lockService;

    /// <summary>
    /// Initializes a new instance of the <see cref="HoldSlotHandler"/> class.
    /// </summary>
    /// <param name="slotRepository">Slot repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="lockService">Optional distributed lock service for concurrency control.</param>
    public HoldSlotHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        IDistributedLockService? lockService = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _lockService = lockService;
    }

    /// <summary>
    /// Executes the 15-minute slot hold operation, strictly preventing double-booking via distributed locking and optimistic concurrency.
    /// </summary>
    /// <param name="request">The hold slot command request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated slot DTO reflecting the reserved status.</returns>
    public async Task<ParkingSlotDto> Handle(HoldSlotCommand request, CancellationToken cancellationToken)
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

        // Layer 1: Redis Distributed Lock to prevent race conditions across server nodes
        IAsyncDisposable? lockHandle = null;
        if (_lockService != null)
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
            // Business rule checks
            if (slot.IsInUse || slot.Status != SlotStatus.Available)
            {
                throw new ConflictException(ParkingStructureMessages.SlotInUse, ErrorCodes.CODE_SLOT_ALREADY_RESERVED);
            }

            if (slot.Floor?.Status == FloorStatus.Maintenance)
            {
                throw new ConflictException(string.Format(ParkingStructureMessages.FloorUnderMaintenance, slot.Floor.Name));
            }

            var oldStatus = slot.Status;
            var reservedUntil = DateTime.UtcNow.AddMinutes(15);
            slot.MarkAsReserved(request.UserId, request.PlateNumber, reservedUntil);

            var history = SlotStatusHistory.Create(
                slot.Id,
                oldStatus,
                SlotStatus.Reserved,
                "Tạm giữ chỗ 15 phút (Pending Reservation)",
                request.UserId.ToString(),
                request.PlateNumber
            );
            slot.StatusHistories.Add(history);

            // Layer 2: Optimistic Locking with RowVersion handling via UnitOfWork
            await _slotRepository.UpdateAsync(slot, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return ParkingSlotDto.From(slot);
        }
        finally
        {
            if (lockHandle != null)
            {
                await lockHandle.DisposeAsync();
            }
        }
    }
}
