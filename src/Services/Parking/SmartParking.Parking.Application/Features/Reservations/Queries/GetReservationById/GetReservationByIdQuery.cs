using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;

/// <summary>
/// Truy vấn lấy thông tin chi tiết của một lượt đặt chỗ theo ID.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
/// <param name="UserId">ID người dùng đang đăng nhập.</param>
/// <param name="IsStaffOrAdmin">Cờ quyền quản trị/nhân viên.</param>
public record GetReservationByIdQuery(
    Guid ReservationId,
    Guid UserId,
    bool IsStaffOrAdmin = false
) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý truy vấn chi tiết đặt chỗ và tính toán số giây đếm ngược còn lại.
/// </summary>
public class GetReservationByIdQueryHandler : IRequestHandler<GetReservationByIdQuery, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;

    public GetReservationByIdQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    public async Task<ReservationDto> Handle(GetReservationByIdQuery request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        if (reservation.UserId != request.UserId && !request.IsStaffOrAdmin)
        {
            throw new UnauthorizedException("Bạn không có quyền xem thông tin lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        return ReservationDto.FromEntity(reservation);
    }
}

