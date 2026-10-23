using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;

public record UpdateSlotStatusCommand(
    string SlotCode,
    SlotStatus NewStatus,
    string? PlateNumber = null,
    Guid? ReservedByUserId = null,
    DateTime? ReservedUntil = null,
    string? Reason = null,
    Guid? LotId = null
) : IRequest<ParkingSlotDto>;

/// <summary>
/// Xử lý lệnh cập nhật trạng thái của ô đỗ xe (Trống, Đặt trước, Đã đỗ, Bảo trì).
/// </summary>
public class UpdateSlotStatusHandler : IRequestHandler<UpdateSlotStatusCommand, ParkingSlotDto>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateSlotStatusHandler(IParkingSlotRepository slotRepository, IUnitOfWork unitOfWork)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Thực thi cập nhật trạng thái ô đỗ xe, lưu lịch sử thay đổi trạng thái và xác nhận giao dịch qua Unit of Work.
    /// </summary>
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
            throw new KeyNotFoundException($"Parking slot with code '{request.SlotCode}' not found.");
        }

        if (!isGuidIdentifier && !request.LotId.HasValue && await _slotRepository.CountByCodeAsync(request.SlotCode, cancellationToken) > 1)
        {
            throw new ConflictException(string.Format(ParkingStructureMessages.SlotCodeAmbiguous, slot.SlotCode));
        }

        // A floor under maintenance takes no new car or booking; cars already there can still leave
        if (slot.Floor?.Status == FloorStatus.Maintenance &&
            request.NewStatus is SlotStatus.Reserved or SlotStatus.Occupied &&
            !slot.IsInUse)
        {
            throw new ConflictException(string.Format(ParkingStructureMessages.FloorUnderMaintenance, slot.Floor.Name));
        }

        var oldStatus = slot.Status;
        var finalStatus = request.NewStatus;

        // Safety Switch Auto-Release (OR-LOT-05):
        // When a vehicle exits and the slot is released to Available, check if PendingStatus is armed.
        if (request.NewStatus == SlotStatus.Available && slot.PendingStatus.HasValue)
        {
            finalStatus = slot.PendingStatus.Value;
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
        }
        else if (slot.IsInUse && request.NewStatus is SlotStatus.Maintenance or SlotStatus.Unavailable)
        {
            // Safety Switch Arming: if Occupied/Reserved and targeted for Maintenance/Unavailable, queue PendingStatus
            slot.SetPendingStatus(request.NewStatus);
        }
        else
        {
            slot.UpdateStatus(request.NewStatus, request.PlateNumber, request.ReservedByUserId, request.ReservedUntil);

            var history = SlotStatusHistory.Create(
                slot.Id,
                oldStatus,
                request.NewStatus,
                request.Reason,
                request.ReservedByUserId?.ToString() ?? "System/Sensor",
                request.PlateNumber
            );
            slot.StatusHistories.Add(history);
        }

        await _slotRepository.UpdateAsync(slot, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ParkingSlotDto.From(slot);
    }
}
