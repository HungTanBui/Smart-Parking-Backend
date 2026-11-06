using MediatR;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Queries.GetMyReservations;

/// <summary>
/// Booking history of the signed-in user (newest first), optionally filtered by status and a search term
/// matched against reservation code, plate number and slot code.
/// </summary>
public record GetMyReservationsQuery(Guid UserId, int Page = 1, int PageSize = 10, ReservationStatus? Status = null, string? Search = null)
    : IRequest<PagedResult<ReservationDto>>;

public class GetMyReservationsQueryHandler : IRequestHandler<GetMyReservationsQuery, PagedResult<ReservationDto>>
{
    public const int MaxPageSize = 50;

    private readonly IReservationRepository _reservationRepository;

    public GetMyReservationsQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    public async Task<PagedResult<ReservationDto>> Handle(GetMyReservationsQuery request, CancellationToken cancellationToken)
    {
        // Clamp instead of rejecting so a client asking for too much still gets a usable page.
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var (items, total) = await _reservationRepository.GetPagedByUserAsync(
            request.UserId, request.Status, request.Search, page, pageSize, cancellationToken);

        var now = DateTime.UtcNow;
        return new PagedResult<ReservationDto>(items.Select(r => ReservationDto.FromEntity(r, now)).ToList(), page, pageSize, total);
    }
}
