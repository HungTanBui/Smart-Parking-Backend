using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;

/// <summary>
/// Command to cancel a pending reservation before payment or expiration.
/// </summary>
/// <param name="ReservationId">Reservation identifier.</param>
/// <param name="UserId">ID of the user requesting cancellation.</param>
/// <param name="IsStaffOrAdmin">Whether caller is staff or administrator.</param>
public record CancelReservationCommand(
    Guid ReservationId,
    Guid UserId,
    bool IsStaffOrAdmin = false
) : IRequest<ReservationDto>;

/// <summary>
/// Handles reservation cancellation, updating state to Cancelled and releasing the slot hold.
/// </summary>
public class CancelReservationCommandHandler : IRequestHandler<CancelReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Initializes a new instance of <see cref="CancelReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Notification sender.</param>
    public CancelReservationCommandHandler(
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
    /// Executes the cancellation logic.
    /// </summary>
    /// <param name="request">The cancel command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Cancelled reservation DTO.</returns>
    public async Task<ReservationDto> Handle(CancelReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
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

        // Release slot in Parking service
        await _parkingSlotGateway.ReleaseSlotHoldAsync(reservation.SlotId, reservation.Id, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notifications.SendAsync(ReservationNotifications.Cancelled(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation);
    }
}
