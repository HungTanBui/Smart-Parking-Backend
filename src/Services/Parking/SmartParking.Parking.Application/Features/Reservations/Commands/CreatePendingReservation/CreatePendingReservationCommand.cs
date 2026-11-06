using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;

/// <summary>
/// Lệnh tạo một lượt giữ chỗ trước 15 phút (Pending Reservation) và tính 100% tiền phí gửi xe.
/// </summary>
/// <param name="UserId">ID người dùng từ JWT Token.</param>
/// <param name="ParkingLotId">ID bãi đỗ xe.</param>
/// <param name="SlotId">ID ô đỗ xe cần giữ; null thì hệ thống tự chọn ô trống.</param>
/// <param name="PlateNumber">Biển số xe đỗ.</param>
/// <param name="VehicleType">Loại xe (car4, suv, ev,...).</param>
/// <param name="StartTime">Thời gian bắt đầu đỗ dự kiến (UTC).</param>
/// <param name="EndTime">Thời gian kết thúc đỗ dự kiến (UTC).</param>
/// <param name="BookingType">"Hourly" (default) or "Monthly"; for Monthly the server sets EndTime = StartTime + 1 month and ignores the client's.</param>
public record CreatePendingReservationCommand(
    Guid UserId,
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null
) : IRequest<ReservationDto>
{
    public bool IsMonthly =>
        Enum.TryParse<Domain.Enums.BookingType>(BookingType, ignoreCase: true, out var type) && type == Domain.Enums.BookingType.Monthly;
}

