using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;

/// <summary>
/// Lệnh hủy lượt giữ chỗ trước khi check-in hoặc hết hạn.
/// The owner, the manager of the reservation's lot and admins may cancel (staff may not, doc Parking/58); anyone
/// else gets 404 so reservation ids cannot be probed.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
/// <param name="Caller">The signed-in caller.</param>
public record CancelReservationCommand(
    Guid ReservationId,
    LotCaller Caller
) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý hủy lượt giữ chỗ và giải phóng ô đỗ về Available.
/// </summary>
public class CancelReservationCommandHandler : IRequestHandler<CancelReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="reservationRepository">Reservations.</param>
    /// <param name="slotRepository">Slots.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    /// <param name="lotAccess">Per-lot permission checks.</param>
    public CancelReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        LotAccess lotAccess)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Thực thi kiểm tra quyền sở hữu, cập nhật trạng thái Cancelled và giải phóng ô đỗ.
    /// </summary>
    public async Task<ReservationDto> Handle(CancelReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null ||
            (reservation.UserId != request.Caller.UserId &&
             !await _lotAccess.CanManageAsync(request.Caller, reservation.ParkingLotId, cancellationToken)))
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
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
        await _notifications.SendAsync(ReservationNotifications.Cancelled(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation);
    }
}

