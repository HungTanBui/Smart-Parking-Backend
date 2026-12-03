using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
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
    private readonly ICustomerProfileClient? _customerProfileClient;

    /// <summary>
    /// Initializes a new instance of <see cref="GetReservationByIdQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="lotAccess">Per-lot permission checks.</param>
    /// <param name="customerProfileClient">Optional Identity gateway used to attach booker contact details.</param>
    public GetReservationByIdQueryHandler(
        IReservationRepository reservationRepository,
        LotAccess lotAccess,
        ICustomerProfileClient? customerProfileClient = null)
    {
        _reservationRepository = reservationRepository;
        _lotAccess = lotAccess;
        _customerProfileClient = customerProfileClient;
    }

    /// <summary>
    /// Executes the query and returns reservation details including booker contact details when available.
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

        var dto = ReservationDto.FromEntity(reservation);
        if (_customerProfileClient == null)
        {
            return dto;
        }

        var customer = await _customerProfileClient.GetByUserIdAsync(reservation.UserId, cancellationToken);
        return customer == null
            ? dto
            : dto with
            {
                CustomerName = customer.FullName,
                CustomerPhone = customer.PhoneNumber,
                CustomerEmail = customer.Email,
            };
    }
}
