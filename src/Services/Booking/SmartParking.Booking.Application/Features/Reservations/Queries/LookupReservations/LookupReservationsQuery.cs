using SmartParking.Booking.Domain.Enums;
using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.LookupReservations;

/// <summary>
/// Staff ticket lookup at one lot, by reservation code or by plate (GAP-LOOKUP).
/// </summary>
/// <param name="LotId">Lot the caller is working at.</param>
/// <param name="Code">Reservation code shown on the driver's ticket (exact match).</param>
/// <param name="Plate">Plate, with or without separators.</param>
/// <param name="Caller">Caller identity and roles.</param>
public record LookupReservationsQuery(Guid LotId, string? Code, string? Plate, LotCaller Caller) : IRequest<IReadOnlyList<ReservationDto>>;

/// <summary>
/// Handles <see cref="LookupReservationsQuery"/>: only staff on duty at the lot, its manager or an admin see its tickets.
/// </summary>
public class LookupReservationsQueryHandler(
    IReservationRepository reservationRepository,
    LotAccess lotAccess) : IRequestHandler<LookupReservationsQuery, IReadOnlyList<ReservationDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ReservationDto>> Handle(LookupReservationsQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code) && string.IsNullOrWhiteSpace(request.Plate))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_LOOKUP_CRITERIA_REQUIRED, ErrorCodes.CODE_BAD_REQUEST);
        }

        if (!await lotAccess.CanOperateAsync(request.Caller, request.LotId, cancellationToken))
        {
            // Staff need to know they are at the wrong lot rather than see an empty result.
            throw new ForbiddenException(ErrorCodes.MSG_LOOKUP_NOT_ON_DUTY, ErrorCodes.CODE_FORBIDDEN);
        }

        var now = DateTime.UtcNow;
        IEnumerable<Reservation> found;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var byCode = await reservationRepository.GetByCodeAsync(request.Code.Trim().ToUpperInvariant(), cancellationToken);
            found = byCode != null && byCode.ParkingLotId == request.LotId
                    && byCode.Status is ReservationStatus.Pending or ReservationStatus.Confirmed
                    && byCode.EndTime >= now
                ? [byCode]
                : [];
        }
        else
        {
            found = await reservationRepository.GetLiveForPlateAtLotAsync(request.Plate!, request.LotId, now, cancellationToken);
        }

        return found.Select(r => ReservationDto.FromEntity(r, now)).ToList();
    }
}
