using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;

/// <summary>
/// Truy vấn lấy thông tin chi tiết của một lượt đặt chỗ theo ID.
/// The owner, staff on duty at the reservation's lot, the lot's manager and admins may read it; anyone else gets 404
/// so reservation ids cannot be probed.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
/// <param name="Caller">The signed-in caller.</param>
public record GetReservationByIdQuery(
    Guid ReservationId,
    LotCaller Caller
) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý truy vấn chi tiết đặt chỗ và tính toán số giây đếm ngược còn lại.
/// </summary>
public class GetReservationByIdQueryHandler : IRequestHandler<GetReservationByIdQuery, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly LotAccess _lotAccess;

    /// <summary>Creates the handler.</summary>
    /// <param name="reservationRepository">Reservations.</param>
    /// <param name="lotAccess">Per-lot permission checks.</param>
    public GetReservationByIdQueryHandler(IReservationRepository reservationRepository, LotAccess lotAccess)
    {
        _reservationRepository = reservationRepository;
        _lotAccess = lotAccess;
    }

    public async Task<ReservationDto> Handle(GetReservationByIdQuery request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null ||
            (reservation.UserId != request.Caller.UserId &&
             !await _lotAccess.CanOperateAsync(request.Caller, reservation.ParkingLotId, cancellationToken)))
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        return ReservationDto.FromEntity(reservation);
    }
}

