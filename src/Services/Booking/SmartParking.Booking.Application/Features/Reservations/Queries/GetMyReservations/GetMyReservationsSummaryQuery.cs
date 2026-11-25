using MediatR;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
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
    private readonly ISessionActivityClient? _sessionActivity;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMyReservationsSummaryQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="sessionActivity">Optional session activity client used to partition live confirmed bookings into waiting vs checked-in.</param>
    public GetMyReservationsSummaryQueryHandler(
        IReservationRepository reservationRepository,
        ISessionActivityClient? sessionActivity = null)
    {
        _reservationRepository = reservationRepository;
        _sessionActivity = sessionActivity;
    }

    /// <summary>
    /// Executes the summary aggregation across all non-failed reservations belonging to the user.
    /// </summary>
    /// <param name="request">Summary query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated counts grouped by the 5 effective UI lifecycle states.</returns>
    public async Task<ReservationHistorySummaryDto> Handle(GetMyReservationsSummaryQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var summary = await _reservationRepository.GetHistorySummaryByUserAsync(
            request.UserId,
            request.Search,
            now,
            cancellationToken);

        var confirmedCount = summary.Confirmed;
        var activeCount = summary.Active;

        if (_sessionActivity != null && confirmedCount > 0)
        {
            var (candidates, _) = await _reservationRepository.GetHistoryPagedByUserAsync(
                request.UserId,
                "confirmed",
                request.Search,
                1,
                50,
                now,
                cancellationToken);

            var checkedInCount = 0;
            foreach (var candidate in candidates)
            {
                if (await IsReservationCheckedInAsync(candidate, now, cancellationToken))
                {
                    checkedInCount++;
                }
            }

            confirmedCount = Math.Max(0, confirmedCount - checkedInCount);
            activeCount += checkedInCount;
        }

        return new ReservationHistorySummaryDto(
            summary.Total,
            summary.PendingPayment,
            confirmedCount,
            activeCount,
            summary.Expired,
            summary.Cancelled);
    }

    private async Task<bool> IsReservationCheckedInAsync(
        Reservation reservation,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (_sessionActivity == null ||
            reservation.Status != ReservationStatus.Confirmed ||
            reservation.EndTime < nowUtc)
        {
            return false;
        }

        try
        {
            if (await _sessionActivity.IsParkedUnderReservationAsync(
                    reservation.PlateNumber,
                    reservation.Id,
                    cancellationToken))
            {
                return true;
            }

            if (reservation.BookingType == BookingType.Monthly &&
                reservation.StartTime <= nowUtc &&
                await _sessionActivity.HasActiveSessionAsync(reservation.PlateNumber, cancellationToken))
            {
                return true;
            }
        }
        catch (ServiceUnavailableException)
        {
            return false;
        }

        return false;
    }
}
