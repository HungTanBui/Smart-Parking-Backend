namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Dịch vụ quản lý timeout giữ chỗ 15 phút (US-4.3) trên Redis.
/// </summary>
public interface IBookingTimeoutService
{
    /// <summary>
    /// Đặt thời gian timeout (mặc định 15 phút) cho lượt đặt chỗ trên Redis.
    /// </summary>
    /// <param name="reservationId">ID lượt đặt chỗ.</param>
    /// <param name="slotId">ID ô đỗ được giữ.</param>
    /// <param name="duration">Thời lượng timeout.</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    Task SetTimeoutAsync(Guid reservationId, Guid slotId, TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>
    /// Xóa bỏ timeout trên Redis khi đặt chỗ đã được thanh toán hoặc người dùng hủy chủ động.
    /// </summary>
    /// <param name="reservationId">ID lượt đặt chỗ.</param>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    Task ClearTimeoutAsync(Guid reservationId, CancellationToken cancellationToken = default);
}

