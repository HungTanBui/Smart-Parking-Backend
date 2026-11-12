using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;

/// <summary>
/// Query to retrieve a reservation by its unique identifier.
/// The owner, staff on duty at the reservation's lot, the lot's manager and admins may read it; anyone else gets 404
/// so reservation ids cannot be probed.
/// </summary>
/// <param name="Id">Reservation identifier.</param>
/// <param name="Caller">The signed-in caller.</param>
public record GetReservationByIdQuery(
    Guid Id,
    LotCaller Caller
) : IRequest<ReservationDto>;

/// <summary>
/// Handles retrieving reservation details by ID.
/// </summary>
public class GetReservationByIdQueryHandler : IRequestHandler<GetReservationByIdQuery, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Initializes a new instance of <see cref="GetReservationByIdQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="lotAccess">Per-lot permission checks.</param>
    public GetReservationByIdQueryHandler(IReservationRepository reservationRepository, LotAccess lotAccess)
    {
        _reservationRepository = reservationRepository;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Executes the query and returns reservation details.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Reservation DTO.</returns>
    public async Task<ReservationDto> Handle(GetReservationByIdQuery request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.Id, cancellationToken);
        if (reservation == null ||
            (reservation.UserId != request.Caller.UserId &&
             !await _lotAccess.CanOperateAsync(request.Caller, reservation.ParkingLotId, cancellationToken)))
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        return ReservationDto.FromEntity(reservation);
    }
}
