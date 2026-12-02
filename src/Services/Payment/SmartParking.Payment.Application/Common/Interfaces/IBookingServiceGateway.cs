namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Categorizes the outcome of asking Booking Service to confirm an order after payment.
/// </summary>
public enum BookingConfirmationStatus
{
    /// <summary>Booking confirmed the reservation or subscription order (including idempotent retry).</summary>
    Confirmed = 0,

    /// <summary>Booking explicitly rejected the confirmation for business rules (e.g., expired or invalid state).</summary>
    Rejected = 1,

    /// <summary>Outcome could not be determined due to timeout, disconnect, or transient service failure.</summary>
    Uncertain = 2
}

/// <summary>
/// Result of a Booking confirmation attempt over gRPC.
/// </summary>
/// <param name="Status">Deterministic or uncertain confirmation status.</param>
/// <param name="Message">Diagnostic or user-facing message returned by Booking or transport layer.</param>
public sealed record BookingConfirmationResult(
    BookingConfirmationStatus Status,
    string? Message = null);

/// <summary>
/// DTO chứa thông tin chi tiết của một lượt đặt chỗ (Booking/Reservation) hoặc đơn vé tháng nhận từ Booking Service.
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
    int? CancellationRefundPercent = null,
    string OrderKind = "Reservation",
    Guid? ConfirmedPaymentTransactionId = null,
    bool IsExtensionOrder = false,
    decimal ExtensionAmount = 0m,
    IReadOnlyList<Guid>? ExtensionIds = null);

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
    /// <param name="bookingId">Booking or subscription order identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking details, or <c>null</c> if missing or unreachable.</returns>
    Task<BookingDetails?> GetBookingDetailsAsync(Guid bookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Xác nhận thanh toán thành công và kích hoạt đặt chỗ chính thức.
    /// </summary>
    /// <param name="bookingId">Booking or subscription order identifier.</param>
    /// <param name="paymentTransactionId">Payment transaction identifier.</param>
    /// <param name="amount">Paid amount in VND.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if confirmed; otherwise <c>false</c>.</returns>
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

    /// <summary>
    /// Confirms a booking or monthly subscription order over gRPC while distinguishing definitive business rejections
    /// from timeouts/transient disconnects (<see cref="BookingConfirmationStatus.Uncertain"/>).
    /// </summary>
    /// <param name="bookingId">Booking or subscription order identifier.</param>
    /// <param name="paymentTransactionId">Payment transaction identifier.</param>
    /// <param name="amount">Paid amount in VND.</param>
    /// <param name="paymentType">Payment type (<c>BookingDeposit</c> or <c>MonthlySubscription</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured confirmation outcome distinguishing <c>Confirmed</c>, <c>Rejected</c>, and <c>Uncertain</c>.</returns>
    async Task<BookingConfirmationResult> ConfirmBookingWithOutcomeAsync(
        Guid bookingId,
        Guid paymentTransactionId,
        long amount,
        string paymentType = "BookingDeposit",
        CancellationToken cancellationToken = default)
    {
        try
        {
            var ok = await ConfirmBookingAsync(bookingId, paymentTransactionId, amount, cancellationToken);
            return new BookingConfirmationResult(
                ok ? BookingConfirmationStatus.Confirmed : BookingConfirmationStatus.Rejected);
        }
        catch (Exception ex)
        {
            return new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, ex.Message);
        }
    }
}

/// <summary>
/// Extension helpers for <see cref="IBookingServiceGateway"/> ensuring safe fallback when legacy callers or
/// unit-test doubles implement only <see cref="IBookingServiceGateway.ConfirmBookingAsync"/>.
/// </summary>
public static class BookingServiceGatewayExtensions
{
    /// <summary>
    /// Calls <see cref="IBookingServiceGateway.ConfirmBookingWithOutcomeAsync"/> and falls back to
    /// <see cref="IBookingServiceGateway.ConfirmBookingAsync"/> if a test double returns <c>null</c>.
    /// </summary>
    /// <param name="gateway">Booking service gateway instance.</param>
    /// <param name="bookingId">Reservation or subscription order identifier.</param>
    /// <param name="paymentTransactionId">Payment transaction identifier.</param>
    /// <param name="amount">Paid amount in VND.</param>
    /// <param name="paymentType">Payment type (<c>BookingDeposit</c> or <c>MonthlySubscription</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A non-null <see cref="BookingConfirmationResult"/>.</returns>
    public static async Task<BookingConfirmationResult> ConfirmWithOutcomeSafeAsync(
        this IBookingServiceGateway gateway,
        Guid bookingId,
        Guid paymentTransactionId,
        long amount,
        string paymentType = "BookingDeposit",
        CancellationToken cancellationToken = default)
    {
        var outcome = await gateway.ConfirmBookingWithOutcomeAsync(
            bookingId,
            paymentTransactionId,
            amount,
            paymentType,
            cancellationToken);

        if (outcome != null)
        {
            return outcome;
        }

        var confirmed = await gateway.ConfirmBookingAsync(
            bookingId,
            paymentTransactionId,
            amount,
            cancellationToken);

        return new BookingConfirmationResult(
            confirmed ? BookingConfirmationStatus.Confirmed : BookingConfirmationStatus.Rejected);
    }
}

