using MediatR;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;

/// <summary>
/// Query to retrieve aggregated lifecycle counts across a user's full reservation history.
/// </summary>
/// <param name="UserId">Owner user identifier.</param>
/// <param name="Search">Optional keyword filter matching history search.</param>
public sealed record GetMyReservationsSummaryQuery(
    Guid UserId,
    string? Search = null
) : IRequest<ReservationHistorySummaryDto>;

/// <summary>
/// Handles <see cref="GetMyReservationsSummaryQuery"/> by returning aggregated lifecycle counts.
/// </summary>
public sealed class GetMyReservationsSummaryQueryHandler : IRequestHandler<GetMyReservationsSummaryQuery, ReservationHistorySummaryDto>
{
    private readonly IReservationRepository _reservationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMyReservationsSummaryQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetMyReservationsSummaryQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Executes the summary aggregation across all non-failed reservations belonging to the user.
    /// </summary>
    /// <param name="request">Summary query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated counts grouped by the 5 effective UI lifecycle states.</returns>
    public async Task<ReservationHistorySummaryDto> Handle(GetMyReservationsSummaryQuery request, CancellationToken cancellationToken)
    {
        var summary = await _reservationRepository.GetHistorySummaryByUserAsync(
            request.UserId,
            request.Search,
            DateTime.UtcNow,
            cancellationToken);

        return new ReservationHistorySummaryDto(
            summary.Total,
            summary.PendingPayment,
            summary.Confirmed,
            summary.Active,
            summary.Expired,
            summary.Cancelled);
    }
}
