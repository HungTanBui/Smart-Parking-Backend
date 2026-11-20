using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetStaffReservations;

/// <summary>Requests a page of reservations at the caller's duty lot.</summary>
/// <param name="LotId">The parking lot to view.</param>
/// <param name="Caller">The authenticated staff member.</param>
/// <param name="Page">The one-based page number.</param>
/// <param name="PageSize">The requested number of rows.</param>
/// <param name="Search">An optional code, plate, or slot fragment.</param>
public sealed record GetStaffReservationsQuery(Guid LotId, LotCaller Caller, int Page, int PageSize, string? Search)
    : IRequest<PagedResult<ReservationDto>>;

/// <summary>Lists reservations after verifying staff duty at the requested lot.</summary>
public sealed class GetStaffReservationsQueryHandler(IReservationRepository repository, LotAccess lotAccess)
    : IRequestHandler<GetStaffReservationsQuery, PagedResult<ReservationDto>>
{
    /// <summary>Checks duty access and returns a page of bookings without customer account details.</summary>
    /// <param name="request">The requested lot and page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newest matching reservations and pagination metadata.</returns>
    public async Task<PagedResult<ReservationDto>> Handle(GetStaffReservationsQuery request, CancellationToken cancellationToken)
    {
        if (request.LotId == Guid.Empty)
        {
            throw new BusinessRuleException("A parking lot is required.", ErrorCodes.CODE_BAD_REQUEST);
        }

        var staffCaller = request.Caller with { IsAdmin = false, IsManager = false };
        if (!await lotAccess.CanOperateAsync(staffCaller, request.LotId, cancellationToken))
        {
            throw new ForbiddenException(ErrorCodes.MSG_LOOKUP_NOT_ON_DUTY, ErrorCodes.CODE_FORBIDDEN);
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);
        var (items, total) = await repository.GetPagedByLotAsync(request.LotId, request.Search, page, pageSize, cancellationToken);
        var now = DateTime.UtcNow;
        return new PagedResult<ReservationDto>(items.Select(item => ReservationDto.FromEntity(item, now)).ToList(), page, pageSize, total);
    }
}
