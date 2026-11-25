using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;

/// <summary>
/// Query to retrieve paginated reservations belonging to the current user filtered by effective lifecycle status.
/// </summary>
/// <param name="UserId">User identifier.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Page size (capped at 50).</param>
/// <param name="Status">Optional lifecycle status filter (<c>pending_payment</c>, <c>confirmed</c>, <c>active</c>, <c>expired</c>, <c>cancelled</c>, <c>all</c>).</param>
/// <param name="Search">Optional keyword search.</param>
public record GetMyReservationsQuery(
    Guid UserId,
    int Page = 1,
    int PageSize = 10,
    string? Status = null,
    string? Search = null
) : IRequest<PagedResult<ReservationDto>>;

/// <summary>
/// Handles retrieving paginated user reservations aligned with the 5 UI lifecycle states.
/// </summary>
public class GetMyReservationsQueryHandler : IRequestHandler<GetMyReservationsQuery, PagedResult<ReservationDto>>
{
    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "all",
        "pending",
        "pending_payment",
        "payment_pending",
        "pendingpayment",
        "paymentpending",
        "confirmed",
        "parking_pending",
        "parkingpending",
        "active",
        "expired",
        "canceled",
        "cancelled",
        "completed"
    };

    private readonly IReservationRepository _reservationRepository;
    private readonly ISessionActivityClient? _sessionActivity;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMyReservationsQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="sessionActivity">Optional session activity client used to verify whether the vehicle has checked into the parking lot.</param>
    public GetMyReservationsQueryHandler(
        IReservationRepository reservationRepository,
        ISessionActivityClient? sessionActivity = null)
    {
        _reservationRepository = reservationRepository;
        _sessionActivity = sessionActivity;
    }

    /// <summary>
    /// Executes the query and returns paginated reservation DTOs filtered by effective lifecycle status.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged result containing reservation DTOs.</returns>
    public async Task<PagedResult<ReservationDto>> Handle(GetMyReservationsQuery request, CancellationToken cancellationToken)
    {
        var normalizedStatus = NormalizeStatus(request.Status);
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);
        var now = DateTime.UtcNow;

        var isActiveFilter = string.Equals(normalizedStatus, "active", StringComparison.OrdinalIgnoreCase);
        var isConfirmedFilter = normalizedStatus is "confirmed" or "parking_pending" or "parkingpending";

        if (_sessionActivity != null && (isActiveFilter || isConfirmedFilter))
        {
            var (candidates, _) = await _reservationRepository.GetHistoryPagedByUserAsync(
                request.UserId,
                normalizedStatus,
                request.Search,
                1,
                50,
                now,
                cancellationToken);

            var matching = new List<ReservationDto>(candidates.Count);
            foreach (var candidate in candidates)
            {
                var isCheckedIn = await IsReservationCheckedInAsync(candidate, now, cancellationToken);
                if ((isActiveFilter && isCheckedIn) || (isConfirmedFilter && !isCheckedIn))
                {
                    matching.Add(ReservationDto.FromEntity(candidate, now, isCheckedIn));
                }
            }

            var pagedDtos = matching
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            return new PagedResult<ReservationDto>(pagedDtos, page, pageSize, matching.Count);
        }

        var (items, total) = await _reservationRepository.GetHistoryPagedByUserAsync(
            request.UserId,
            normalizedStatus,
            request.Search,
            page,
            pageSize,
            now,
            cancellationToken);

        if (isActiveFilter)
        {
            return new PagedResult<ReservationDto>(Array.Empty<ReservationDto>(), page, pageSize, 0);
        }

        var dtos = new List<ReservationDto>(items.Count);
        foreach (var item in items)
        {
            var isCheckedIn = await IsReservationCheckedInAsync(item, now, cancellationToken);
            dtos.Add(ReservationDto.FromEntity(item, now, isCheckedIn));
        }

        return new PagedResult<ReservationDto>(dtos, page, pageSize, total);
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

    private static string? NormalizeStatus(string? rawStatus)
    {
        if (string.IsNullOrWhiteSpace(rawStatus))
        {
            return null;
        }

        var trimmed = rawStatus.Trim().ToLowerInvariant();
        if (!AllowedStatuses.Contains(trimmed))
        {
            throw new BusinessRuleException(
                $"Trạng thái lọc đặt chỗ '{rawStatus}' không hợp lệ.",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        return trimmed == "all" ? null : trimmed;
    }
}
