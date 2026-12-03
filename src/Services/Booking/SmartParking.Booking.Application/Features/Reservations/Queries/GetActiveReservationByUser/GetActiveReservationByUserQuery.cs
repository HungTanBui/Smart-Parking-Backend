using MediatR;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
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
    private readonly ISessionActivityClient? _sessionActivity;

    /// <summary>
    /// Initializes a new instance of <see cref="GetActiveReservationByUserQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="sessionActivity">Optional session activity client used to verify whether the vehicle has checked into the lot.</param>
    public GetActiveReservationByUserQueryHandler(
        IReservationRepository reservationRepository,
        ISessionActivityClient? sessionActivity = null)
    {
        _reservationRepository = reservationRepository;
        _sessionActivity = sessionActivity;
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
        if (reservation == null)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var isCheckedIn = false;
        if (_sessionActivity != null &&
            reservation.Status == ReservationStatus.Confirmed &&
            reservation.EndTime >= now)
        {
            try
            {
                isCheckedIn = await _sessionActivity.IsParkedUnderReservationAsync(
                    reservation.PlateNumber,
                    reservation.Id,
                    cancellationToken) ||
                    (reservation.BookingType == BookingType.Monthly &&
                     reservation.StartTime <= now &&
                     await _sessionActivity.HasActiveSessionAsync(reservation.PlateNumber, cancellationToken));
            }
            catch (ServiceUnavailableException)
            {
                isCheckedIn = false;
            }
        }

        return ReservationDto.FromEntity(reservation, now, isCheckedIn);
    }
}
