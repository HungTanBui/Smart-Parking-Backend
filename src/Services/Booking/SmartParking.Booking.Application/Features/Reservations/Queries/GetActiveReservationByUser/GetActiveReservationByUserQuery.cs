using MediatR;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetActiveReservationByUser;

/// <summary>
/// Query to retrieve the currently active (Pending or Confirmed) reservation for a user.
/// </summary>
/// <param name="UserId">User identifier.</param>
public record GetActiveReservationByUserQuery(Guid UserId) : IRequest<ReservationDto?>;

/// <summary>
/// Handles retrieving the active reservation for a user.
/// </summary>
public class GetActiveReservationByUserQueryHandler : IRequestHandler<GetActiveReservationByUserQuery, ReservationDto?>
{
    private readonly IReservationRepository _reservationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetActiveReservationByUserQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetActiveReservationByUserQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Executes the query and returns the active reservation or null.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Active reservation DTO or null.</returns>
    public async Task<ReservationDto?> Handle(GetActiveReservationByUserQuery request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetActiveByUserIdAsync(request.UserId, cancellationToken);
        return reservation == null ? null : ReservationDto.FromEntity(reservation);
    }
}
