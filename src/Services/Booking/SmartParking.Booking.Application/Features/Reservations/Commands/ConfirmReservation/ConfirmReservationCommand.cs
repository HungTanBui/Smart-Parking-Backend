using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;

/// <summary>
/// Command to confirm payment for a pending reservation.
/// Only Payment Service sends it (gRPC ConfirmBooking, after it has taken the money from the wallet); the public
/// REST route that let a customer confirm without paying was removed, so there is no caller to check here.
/// </summary>
/// <param name="ReservationId">Reservation identifier.</param>
public record ConfirmReservationCommand(Guid ReservationId) : IRequest<ReservationDto>;

/// <summary>
/// Handles confirmation of a reservation and extends the slot hold until EndTime.
/// </summary>
public class ConfirmReservationCommandHandler : IRequestHandler<ConfirmReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Notification sender.</param>
    public ConfirmReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        INotificationSender notifications)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
    }

    /// <summary>
    /// Validates and confirms the reservation, updating slot reservation in Parking service.
    /// </summary>
    /// <param name="request">The confirm reservation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated reservation DTO.</returns>
    public async Task<ReservationDto> Handle(ConfirmReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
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

        // Extend hold in Parking service until EndTime
        await _parkingSlotGateway.HoldSlotAsync(
            reservation.SlotId,
            reservation.Id,
            reservation.EndTime,
            reservation.UserId,
            reservation.PlateNumber,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notifications.SendAsync(ReservationNotifications.Confirmed(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation, now);
    }
}
