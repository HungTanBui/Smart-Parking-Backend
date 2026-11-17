namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// DTO chứa thông tin chi tiết của một lượt đặt chỗ (Booking/Reservation) nhận từ Parking Service.
/// </summary>
public record BookingDetails(
    Guid Id,
    string Code,
    Guid UserId,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string PlateNumber,
    string Status,
    decimal TotalAmount,
    bool IsHoldExpired,
    DateTime HoldExpiresAt,
    DateTime? CancelledAt = null,
    int? CancellationRefundPercent = null);

/// <summary>
/// Cổng giao tiếp liên dịch vụ với phân hệ quản lý Đặt chỗ (Booking/Parking).
/// </summary>
public interface IBookingServiceGateway
{
    /// <summary>
    /// Lấy thông tin chi tiết và trạng thái của lượt đặt chỗ theo ID.
    /// </summary>
    Task<BookingDetails?> GetBookingDetailsAsync(Guid bookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Xác nhận thanh toán thành công và kích hoạt đặt chỗ chính thức.
    /// </summary>
    Task<bool> ConfirmBookingAsync(Guid bookingId, Guid paymentTransactionId, long amount, CancellationToken cancellationToken = default);
}

