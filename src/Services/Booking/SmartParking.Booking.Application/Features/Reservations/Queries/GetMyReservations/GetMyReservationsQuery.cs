using MediatR;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;

/// <summary>
/// Query to retrieve paginated reservations belonging to the current user.
/// </summary>
/// <param name="UserId">User identifier.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Page size (capped at 50).</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Search">Optional keyword search.</param>
public record GetMyReservationsQuery(
    Guid UserId,
    int Page = 1,
    int PageSize = 10,
    ReservationStatus? Status = null,
    string? Search = null
) : IRequest<PagedResult<ReservationDto>>;

/// <summary>
/// Handles retrieving paginated user reservations.
/// </summary>
public class GetMyReservationsQueryHandler : IRequestHandler<GetMyReservationsQuery, PagedResult<ReservationDto>>
{
    private readonly IReservationRepository _reservationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMyReservationsQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetMyReservationsQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Executes the query and returns paginated reservation DTOs.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged result containing reservation DTOs.</returns>
    public async Task<PagedResult<ReservationDto>> Handle(GetMyReservationsQuery request, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var (items, total) = await _reservationRepository.GetPagedByUserAsync(
            request.UserId,
            request.Status,
            request.Search,
            page,
            pageSize,
            cancellationToken);

        var now = DateTime.UtcNow;
        var dtos = items.Select(r => ReservationDto.FromEntity(r, now)).ToList();

        return new PagedResult<ReservationDto>(dtos, page, pageSize, total);
    }
}
