using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;

/// <summary>
/// Lệnh hủy lượt giữ chỗ trước khi check-in hoặc hết hạn.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
/// <param name="UserId">ID người dùng gọi lệnh.</param>
/// <param name="IsStaffOrAdmin">Cờ xác định quyền nhân viên/quản trị viên.</param>
public record CancelReservationCommand(
    Guid ReservationId,
    Guid UserId,
    bool IsStaffOrAdmin = false
) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý hủy lượt giữ chỗ và giải phóng ô đỗ về Available.
/// </summary>
public class CancelReservationCommandHandler : IRequestHandler<CancelReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CancelReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Thực thi kiểm tra quyền sở hữu, cập nhật trạng thái Cancelled và giải phóng ô đỗ.
    /// </summary>
    public async Task<ReservationDto> Handle(CancelReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        if (reservation.UserId != request.UserId && !request.IsStaffOrAdmin)
        {
            throw new UnauthorizedException("Bạn không có quyền thao tác trên lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        if (reservation.Status != ReservationStatus.Pending)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_CANNOT_BE_CANCELLED, ErrorCodes.CODE_RESERVATION_CANNOT_BE_CANCELLED);
        }

        reservation.MarkAsCancelled();
        _reservationRepository.Update(reservation);

        // Giải phóng ô đỗ nếu ô vẫn đang được giữ bởi lượt đặt chỗ này
        var slot = await _slotRepository.GetByIdAsync(reservation.SlotId, cancellationToken);
        if (slot != null && SlotAvailability.IsHeldBy(slot, reservation))
        {
            slot.MarkAsAvailable();
            await _slotRepository.UpdateAsync(slot, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ReservationDto.FromEntity(reservation);
    }
}

