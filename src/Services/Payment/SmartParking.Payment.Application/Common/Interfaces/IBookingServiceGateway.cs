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
/// Booking or subscription reference metadata owned by a parking lot for payment attribution and display.
/// </summary>
/// <param name="ReferenceId">Reservation, subscription, or subscription-order ID.</param>
/// <param name="PlateNumber">Registered vehicle license plate.</param>
/// <param name="VehicleType">Vehicle category or engine type code.</param>
/// <param name="TransactionType">Classified transaction type (e.g. HourlyBooking, MonthlyBooking, MonthlySubscription, MonthlyRenewal).</param>
public sealed record BookingOrderReferenceMetadata(
    string ReferenceId,
    string PlateNumber,
    string VehicleType,
    string TransactionType);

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

    /// <summary>
    /// Lấy toàn bộ ID đặt chỗ, vé tháng và đơn gia hạn vé tháng thuộc một bãi đỗ để đối soát doanh thu.
    /// </summary>
    /// <param name="parkingLotId">ID bãi đỗ cần lấy tham chiếu.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Danh sách mã tham chiếu đơn hàng của bãi đỗ.</returns>
    Task<IReadOnlyList<string>> GetLotOrderReferencesAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets reservation, subscription, and order references with vehicle plate, type, and transaction classification for a lot.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="BookingOrderReferenceMetadata"/> items for the lot.</returns>
    Task<IReadOnlyList<BookingOrderReferenceMetadata>> GetLotOrderReferenceDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);
}

