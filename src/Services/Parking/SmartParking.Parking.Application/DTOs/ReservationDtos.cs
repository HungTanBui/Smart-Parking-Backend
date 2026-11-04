using System.Text.Json.Serialization;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Yêu cầu tạo một lượt giữ chỗ trước 15 phút (Pending Reservation).
/// </summary>
public sealed record CreateReservationRequest(
    Guid ParkingLotId,
    Guid? SlotId,
    string PlateNumber,
    string? VehicleType,
    DateTime StartTime,
    DateTime EndTime);

/// <summary>
/// Yêu cầu hủy lượt đặt chỗ (US-4.3).
/// </summary>
public sealed record CancelReservationRequest(
    [property: JsonPropertyName("reason")] string? Reason = null);

/// <summary>
/// Dữ liệu phản hồi khi hủy đặt chỗ thành công theo chuẩn US-4.3.
/// </summary>
public sealed record CancelReservationResponseData
{
    [JsonPropertyName("booking_id")]
    public string BookingId { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = "CANCELLED";

    [JsonPropertyName("refund_status")]
    public string RefundStatus { get; init; } = "NO_REFUND";

    [JsonPropertyName("refund_amount")]
    public long RefundAmount { get; init; }

    [JsonPropertyName("cancelled_at")]
    public DateTime CancelledAt { get; init; }
}

/// <summary>
/// Kết quả tổng hợp trả về từ CancelReservationCommandHandler.
/// </summary>
public sealed record CancelReservationResult(
    CancelReservationResponseData Data,
    string Message,
    Guid SlotId,
    Guid FloorId,
    ReservationDto Reservation);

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
    string? CancellationReason = null,
    string? RefundStatus = null,
    long RefundAmount = 0)
{
    /// <summary>
    /// Chuyển đổi từ Domain Entity sang ReservationDto với số giây đếm ngược còn lại tính động.
    /// </summary>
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
            entity.CancellationReason,
            entity.RefundStatus,
            entity.RefundAmount);
    }
}
