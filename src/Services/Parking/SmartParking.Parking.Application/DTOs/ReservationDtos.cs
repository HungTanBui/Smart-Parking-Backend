using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Yêu cầu tạo một lượt giữ chỗ trước 15 phút (Pending Reservation).
/// </summary>
/// <param name="ParkingLotId">ID bãi đỗ xe.</param>
/// <param name="SlotId">ID ô đỗ cần giữ chỗ.</param>
/// <param name="PlateNumber">Biển số xe đỗ.</param>
/// <param name="VehicleType">Loại phương tiện (mặc định car4 nếu không truyền).</param>
/// <param name="StartTime">Thời điểm bắt đầu đỗ dự kiến (UTC).</param>
/// <param name="EndTime">Thời điểm kết thúc đỗ dự kiến (UTC). Ignored for a monthly booking.</param>
/// <param name="BookingType">"Hourly" (default) or "Monthly".</param>
public sealed record CreateReservationRequest(
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null);

/// <summary>
/// DTO chứa thông tin đặt chỗ được rút gọn (JSON Slimming), chỉ gồm các thông tin cần thiết cho Client.
/// </summary>
public sealed record ReservationDto(
    Guid Id,
    string ReservationCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string PlateNumber,
    string VehicleType,
    DateTime StartTime,
    DateTime EndTime,
    DateTime HoldExpiresAt,
    int RemainingHoldSeconds,
    string Status,
    long TotalAmount,
    DateTime? ConfirmedAt = null,
    DateTime? CancelledAt = null,
    string? ParkingLotName = null,
    string BookingType = "Hourly")
{
    /// <summary>
    /// Chuyển đổi từ Domain Entity sang ReservationDto với số giây đếm ngược còn lại tính động.
    /// </summary>
    /// <param name="entity">Thực thể Reservation.</param>
    /// <param name="nowUtc">Thời điểm UTC tính toán (mặc định UtcNow).</param>
    /// <returns>Đối tượng <see cref="ReservationDto"/>.</returns>
    public static ReservationDto FromEntity(Reservation entity, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var remainingSeconds = entity.Status == ReservationStatus.Pending && entity.HoldExpiresAt > now
            ? (int)Math.Min(900, Math.Max(0, Math.Ceiling((entity.HoldExpiresAt - now).TotalSeconds)))
            : 0;

        return new ReservationDto(
            entity.Id,
            entity.ReservationCode,
            entity.ParkingLotId,
            entity.SlotId,
            entity.SlotCode,
            entity.PlateNumber,
            entity.VehicleType,
            entity.StartTime,
            entity.EndTime,
            entity.HoldExpiresAt,
            remainingSeconds,
            entity.Status.ToString(),
            entity.TotalAmount,
            entity.ConfirmedAt,
            entity.CancelledAt,
            // The navigation is only loaded by list queries; other callers leave it null.
            entity.ParkingLot?.Name,
            entity.BookingType.ToString());
    }
}

