using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Queries.GetActiveReservationByUser;

/// <summary>
/// Truy vấn lượt đặt chỗ / giữ chỗ hiện tại đang hoạt động (Pending hoặc Confirmed) của người dùng.
/// </summary>
/// <param name="UserId">ID người dùng đang đăng nhập.</param>
public record GetActiveReservationByUserQuery(Guid UserId) : IRequest<ReservationDto?>;

/// <summary>
/// Xử lý lấy thông tin lượt đặt chỗ active của người dùng phục vụ hiển thị đếm ngược trên giao diện.
/// </summary>
public class GetActiveReservationByUserQueryHandler : IRequestHandler<GetActiveReservationByUserQuery, ReservationDto?>
{
    private readonly IReservationRepository _reservationRepository;

    public GetActiveReservationByUserQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    public async Task<ReservationDto?> Handle(GetActiveReservationByUserQuery request, CancellationToken cancellationToken)
    {
        var active = await _reservationRepository.GetActiveByUserIdAsync(request.UserId, cancellationToken);
        return active != null ? ReservationDto.FromEntity(active) : null;
    }
}

