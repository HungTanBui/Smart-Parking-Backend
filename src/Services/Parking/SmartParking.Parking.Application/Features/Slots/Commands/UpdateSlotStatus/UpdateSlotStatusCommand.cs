using MediatR;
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
    string? Reason = null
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
        var slot = await _slotRepository.GetByCodeAsync(request.SlotCode, cancellationToken)
            ?? throw new KeyNotFoundException($"Parking slot with code '{request.SlotCode}' not found.");

        var oldStatus = slot.Status;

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
        await _slotRepository.UpdateAsync(slot, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new ParkingSlotDto(
            slot.Id,
            slot.SlotCode,
            slot.FloorId,
            slot.ZoneId,
            slot.Zone?.ZoneCode ?? string.Empty,
            slot.Zone?.ZoneName ?? string.Empty,
            slot.SlotNumber,
            slot.Status,
            slot.SlotType,
            slot.IsNearElevator,
            slot.PositionX,
            slot.PositionY,
            slot.PositionZ,
            slot.RotationY,
            slot.CurrentPlateNumber,
            slot.ReservedByUserId,
            slot.ReservedUntil,
            slot.LastStatusChangedAt
        );
    }
}
