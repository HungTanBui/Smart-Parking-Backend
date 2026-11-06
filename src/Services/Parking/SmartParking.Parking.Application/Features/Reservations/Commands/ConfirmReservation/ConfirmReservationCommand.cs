using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservation;

/// <summary>
/// Lệnh xác nhận thanh toán thành công cho một lượt đặt chỗ Pending.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
/// <param name="UserId">ID người dùng (nếu có, dùng kiểm tra quyền sở hữu).</param>
/// <param name="IsStaffOrAdmin">Cờ xác định quyền nhân viên/quản trị viên hoặc gọi nội bộ từ Payment Service.</param>
public record ConfirmReservationCommand(
    Guid ReservationId,
    Guid? UserId = null,
    bool IsStaffOrAdmin = false
) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý xác nhận thanh toán lượt đặt chỗ, chuyển trạng thái sang Confirmed và gia hạn giữ ô đỗ tới EndTime.
/// </summary>
public class ConfirmReservationCommandHandler : IRequestHandler<ConfirmReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ConfirmReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Thực thi kiểm tra nghiệp vụ, xác nhận đặt chỗ và gia hạn giữ ô đỗ.
    /// </summary>
    public async Task<ReservationDto> Handle(ConfirmReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        if (request.UserId.HasValue && !request.IsStaffOrAdmin && reservation.UserId != request.UserId.Value)
        {
            throw new UnauthorizedException("Bạn không có quyền thao tác trên lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        if (reservation.Status != ReservationStatus.Pending)
        {
            throw new BusinessRuleException(
                $"Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: {reservation.Status}).",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        var now = DateTime.UtcNow;
        if (reservation.IsHoldExpired(now))
        {
            throw new BusinessRuleException(
                "Lượt đặt chỗ đã quá hạn tạm giữ 15 phút và không thể xác nhận.",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        reservation.MarkAsConfirmed();
        _reservationRepository.Update(reservation);

        // Gia hạn giữ ô đỗ tới hết giờ đặt chỗ dự kiến (EndTime)
        var slot = await _slotRepository.GetByIdAsync(reservation.SlotId, cancellationToken);
        if (slot != null)
        {
            slot.MarkAsReserved(reservation.UserId, reservation.PlateNumber, reservation.EndTime);
            await _slotRepository.UpdateAsync(slot, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ReservationDto.FromEntity(reservation, now);
    }
}

