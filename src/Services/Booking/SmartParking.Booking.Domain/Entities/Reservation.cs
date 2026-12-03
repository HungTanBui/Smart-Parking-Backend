using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Entities;

/// <summary>
/// Đại diện cho một lượt đặt chỗ trước (Reservation) một vị trí đỗ tại bãi xe.
/// </summary>
public class Reservation
{
    /// <summary>
    /// Maximum allowed total length (in hours) for an hourly reservation, including extensions (7 days).
    /// </summary>
    public const int MaxHourlyDurationHours = 7 * 24;

    /// <summary>
    /// Mã định danh duy nhất của lượt đặt chỗ (GUID).
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Mã đặt chỗ thân thiện với người dùng (ví dụ: RES-20261104-582910).
    /// </summary>
    public string ReservationCode { get; private set; } = string.Empty;

    /// <summary>
    /// ID bãi đỗ xe được đặt.
    /// </summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>
    /// Tên bãi đỗ xe snapshot tại thời điểm đặt.
    /// </summary>
    public string? ParkingLotName { get; private set; }

    /// <summary>
    /// ID tầng đỗ.
    /// </summary>
    public Guid FloorId { get; private set; }

    /// <summary>
    /// ID khu vực đỗ.
    /// </summary>
    public Guid ZoneId { get; private set; }

    /// <summary>
    /// ID ô đỗ được giữ chỗ.
    /// </summary>
    public Guid SlotId { get; private set; }

    /// <summary>
    /// Snapshot mã ô đỗ (ví dụ: A-12, B1-05).
    /// </summary>
    public string SlotCode { get; private set; } = string.Empty;

    /// <summary>
    /// ID khách hàng thực hiện đặt chỗ.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Biển số xe được đăng ký đỗ.
    /// </summary>
    public string PlateNumber { get; private set; } = string.Empty;

    /// <summary>
    /// Loại phương tiện (car4, suv, ev,...).
    /// </summary>
    public string VehicleType { get; private set; } = "car4";

    /// <summary>
    /// Thời điểm bắt đầu đỗ dự kiến (UTC).
    /// </summary>
    public DateTime StartTime { get; private set; }

    /// <summary>
    /// Thời điểm kết thúc đỗ dự kiến (UTC).
    /// </summary>
    public DateTime EndTime { get; private set; }

    /// <summary>
    /// Thời điểm hết hạn tạm giữ 15 phút (UTC).
    /// </summary>
    public DateTime HoldExpiresAt { get; private set; }

    /// <summary>
    /// Trạng thái của lượt đặt chỗ.
    /// </summary>
    public ReservationStatus Status { get; private set; } = ReservationStatus.Pending;

    /// <summary>
    /// 100% tổng tiền phí gửi xe khách cần thanh toán sau khi áp dụng ưu đãi (VND).
    /// </summary>
    public long TotalAmount { get; private set; }

    /// <summary>
    /// Giá gốc trước giảm giá voucher (Base + Overnight + Peak), VND. NULL ở các đơn cũ hơn.
    /// </summary>
    public long? OriginalAmount { get; private set; }

    /// <summary>
    /// Phần phí gửi xe cơ bản theo khung giờ (hoặc vé tháng) trước phụ thu, VND.
    /// </summary>
    public long? BaseAmount { get; private set; }

    /// <summary>
    /// Phần phụ thu qua đêm (VND), nếu có.
    /// </summary>
    public long? OvernightAmount { get; private set; }

    /// <summary>
    /// Mã voucher giảm giá đã áp dụng cho đơn đặt chỗ (nếu có).
    /// </summary>
    public string? VoucherCode { get; private set; }

    /// <summary>
    /// Số tiền được giảm trực tiếp từ voucher (VND).
    /// </summary>
    public long? DiscountAmount { get; private set; }

    /// <summary>
    /// Peak-hour surcharge already included in <see cref="TotalAmount"/>, whole VND. NULL = booked before
    /// time-segmented peak pricing (its stay keeps the old rule at check-out); every new booking stores a value, 0 when
    /// no minute falls in a peak window.
    /// </summary>
    public long? PeakSurchargeVnd { get; private set; }

    /// <summary>
    /// Minutes of the booking billed inside peak windows (the Peak lines of the fee); NULL like <see cref="PeakSurchargeVnd"/>.
    /// </summary>
    public int? PeakMinutes { get; private set; }

    /// <summary>
    /// Whether the price was computed with time-segmented peak pricing (false for bookings made before it).
    /// </summary>
    public bool IsSegmentedPriced => PeakSurchargeVnd.HasValue;

    /// <summary>
    /// Thời điểm tạo yêu cầu đặt chỗ (UTC).
    /// </summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>
    /// Thời điểm cập nhật trạng thái gần nhất (UTC).
    /// </summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>
    /// Thời điểm xác nhận thanh toán thành công (UTC).
    /// </summary>
    public DateTime? ConfirmedAt { get; private set; }

    /// <summary>
    /// Mã giao dịch thanh toán đã xác nhận lượt đặt chỗ này.
    /// </summary>
    public Guid? ConfirmedPaymentTransactionId { get; private set; }

    /// <summary>
    /// Thời điểm hủy giữ chỗ (UTC).
    /// </summary>
    public DateTime? CancelledAt { get; private set; }

    /// <summary>
    /// Share of the money paid before the cancel that goes back to the driver (0-100). Payment applies it to
    /// deposits paid before <see cref="CancelledAt"/>; money arriving after the cancel is always refunded in full.
    /// </summary>
    public int? CancellationRefundPercent { get; private set; }

    /// <summary>
    /// Lý do thất bại (nếu có).
    /// </summary>
    public string? FailureReason { get; private set; }

    /// <summary>
    /// Hourly (priced by duration) or Monthly (EndTime = StartTime + 1 month, priced at the monthly fee).
    /// </summary>
    public BookingType BookingType { get; private set; } = BookingType.Hourly;

    /// <summary>
    /// Concurrency token chống ghi đè dữ liệu đồng thời.
    /// </summary>
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private Reservation() { }

    /// <summary>
    /// Tạo một lượt đặt chỗ mới ở trạng thái tạm giữ (Pending) 15 phút.
    /// </summary>
    /// <param name="parkingLotId">ID bãi đỗ xe.</param>
    /// <param name="floorId">ID tầng đỗ.</param>
    /// <param name="zoneId">ID khu vực.</param>
    /// <param name="slotId">ID ô đỗ.</param>
    /// <param name="slotCode">Mã hiển thị ô đỗ.</param>
    /// <param name="userId">ID người dùng đặt chỗ.</param>
    /// <param name="plateNumber">Biển số xe.</param>
    /// <param name="vehicleType">Loại phương tiện.</param>
    /// <param name="startTime">Thời gian bắt đầu dự kiến (UTC).</param>
    /// <param name="endTime">Thời gian kết thúc dự kiến (UTC).</param>
    /// <param name="totalAmount">100% chi phí gửi xe tính toán (VND).</param>
    /// <param name="holdDurationMinutes">Số phút tạm giữ (mặc định 15 phút).</param>
    /// <param name="bookingType">Loại đặt chỗ (Hourly hoặc Monthly).</param>
    /// <param name="parkingLotName">Tên bãi đỗ xe snapshot.</param>
    /// <param name="peakSurchargeVnd">Peak-hour surcharge already included in <paramref name="totalAmount"/>, whole VND.</param>
    /// <param name="peakMinutes">Minutes billed inside peak windows.</param>
    /// <returns>Thực thể <see cref="Reservation"/> vừa khởi tạo.</returns>
    /// <exception cref="ArgumentOutOfRangeException">When the surcharge is negative or above the total, or the minutes are negative.</exception>
    public static Reservation CreatePending(
        Guid parkingLotId,
        Guid floorId,
        Guid zoneId,
        Guid slotId,
        string slotCode,
        Guid userId,
        string plateNumber,
        string vehicleType,
        DateTime startTime,
        DateTime endTime,
        long totalAmount,
        int holdDurationMinutes = 15,
        BookingType bookingType = BookingType.Hourly,
        string? parkingLotName = null,
        long peakSurchargeVnd = 0,
        int peakMinutes = 0,
        long? originalAmount = null,
        long? baseAmount = null,
        long? overnightAmount = null,
        string? voucherCode = null,
        long? discountAmount = null)
    {
        var grossTotal = Math.Max(totalAmount, originalAmount ?? totalAmount);
        // The surcharge is a part of the gross total; anything else means a pricing bug upstream, not a price to charge
        if (peakSurchargeVnd < 0 || peakSurchargeVnd > grossTotal)
        {
            throw new ArgumentOutOfRangeException(nameof(peakSurchargeVnd), peakSurchargeVnd,
                "Peak surcharge must be between 0 and the total amount.");
        }

        if (peakMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(peakMinutes), peakMinutes, "Peak minutes must not be negative.");
        }

        var now = DateTime.UtcNow;
        var code = GenerateReservationCode(now);

        return new Reservation
        {
            Id = Guid.NewGuid(),
            ReservationCode = code,
            ParkingLotId = parkingLotId,
            ParkingLotName = parkingLotName,
            FloorId = floorId,
            ZoneId = zoneId,
            SlotId = slotId,
            SlotCode = slotCode.Trim().ToUpperInvariant(),
            UserId = userId,
            PlateNumber = plateNumber.Trim().ToUpperInvariant(),
            VehicleType = string.IsNullOrWhiteSpace(vehicleType) ? "car4" : vehicleType.Trim().ToLowerInvariant(),
            StartTime = startTime,
            EndTime = endTime,
            HoldExpiresAt = now.AddMinutes(holdDurationMinutes),
            Status = ReservationStatus.Pending,
            TotalAmount = Math.Max(0, totalAmount),
            OriginalAmount = originalAmount,
            BaseAmount = baseAmount,
            OvernightAmount = overnightAmount,
            VoucherCode = string.IsNullOrWhiteSpace(voucherCode) ? null : voucherCode.Trim().ToUpperInvariant(),
            DiscountAmount = discountAmount,
            PeakSurchargeVnd = peakSurchargeVnd,
            PeakMinutes = peakMinutes,
            BookingType = bookingType,
            CreatedAt = now
        };
    }

    /// <summary>
    /// Đánh dấu đặt chỗ đã được thanh toán 100% tiền bãi đỗ thành công và lưu mã giao dịch thanh toán.
    /// </summary>
    /// <param name="paymentTransactionId">Optional verified payment transaction ID from Payment service.</param>
    public void MarkAsConfirmed(Guid? paymentTransactionId = null)
    {
        if (Status != ReservationStatus.Pending)
        {
            throw new InvalidOperationException($"Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: {Status}).");
        }
        Status = ReservationStatus.Confirmed;
        ConfirmedPaymentTransactionId = paymentTransactionId;
        ConfirmedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Hủy bỏ yêu cầu giữ chỗ trước khi check-in hoặc hết hạn.
    /// </summary>
    public void MarkAsCancelled(int? refundPercent = null)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Confirmed))
        {
            throw new InvalidOperationException($"Chỉ có thể hủy lượt đặt chỗ ở trạng thái Pending hoặc Confirmed (hiện tại: {Status}).");
        }
        Status = ReservationStatus.Cancelled;
        CancelledAt = DateTime.UtcNow;
        CancellationRefundPercent = refundPercent is null ? null : Math.Clamp(refundPercent.Value, 0, 100);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Đánh dấu yêu cầu giữ chỗ đã hết hạn 15 phút do không hoàn tất thanh toán.
    /// </summary>
    public void MarkAsExpired()
    {
        if (Status != ReservationStatus.Pending)
        {
            throw new InvalidOperationException($"Chỉ có thể đánh dấu hết hạn lượt đặt chỗ ở trạng thái Pending (hiện tại: {Status}).");
        }
        Status = ReservationStatus.Expired;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Đánh dấu xe đã check-in thành công vào bãi đỗ.
    /// </summary>
    public void MarkAsCompleted()
    {
        // Completing anything but a paid, live booking would let a prepaid amount be consumed again (F2).
        if (Status != ReservationStatus.Confirmed)
        {
            throw new InvalidOperationException($"Chỉ có thể hoàn tất lượt đặt chỗ ở trạng thái Confirmed (hiện tại: {Status}).");
        }
        Status = ReservationStatus.Completed;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Đánh dấu lượt đặt chỗ thất bại (ví dụ khi gọi giữ ô thất bại).
    /// </summary>
    /// <param name="reason">Lý do thất bại.</param>
    public void MarkAsFailed(string reason)
    {
        if (Status != ReservationStatus.Pending)
        {
            throw new InvalidOperationException($"Chỉ có thể đánh dấu thất bại lượt đặt chỗ ở trạng thái Pending (hiện tại: {Status}).");
        }
        Status = ReservationStatus.Failed;
        FailureReason = reason;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Kiểm tra xem lượt giữ chỗ này có đang ở trạng thái Pending và đã quá hạn 15 phút chưa.
    /// </summary>
    /// <param name="nowUtc">Thời điểm hiện tại (UTC).</param>
    /// <returns>True nếu đã quá hạn giữ chỗ.</returns>
    public bool IsHoldExpired(DateTime nowUtc) => Status == ReservationStatus.Pending && HoldExpiresAt <= nowUtc;

    /// <summary>
    /// Sinh mã đặt chỗ duy nhất theo định dạng RES-YYYYMMDD-XXXXXX.
    /// </summary>
    private static string GenerateReservationCode(DateTime date)
    {
        var datePart = date.ToString("yyyyMMdd");
        var randomPart = Random.Shared.Next(100000, 999999);
        return $"RES-{datePart}-{randomPart}";
    }

    /// <summary>
    /// Moves a paid booking to another slot of the same lot when its own slot is still taken at hold time (B-01).
    /// </summary>
    public void ReassignSlot(Guid slotId, string slotCode, Guid floorId, Guid zoneId)
    {
        if (Status != ReservationStatus.Confirmed)
        {
            throw new InvalidOperationException($"Chỉ có thể đổi ô cho lượt đặt chỗ đã xác nhận (hiện tại: {Status}).");
        }

        SlotId = slotId;
        SlotCode = slotCode;
        FloorId = floorId;
        ZoneId = zoneId;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Extends the end time of a confirmed hourly reservation immediately so the slot stays protected.
    /// </summary>
    /// <param name="newEndUtc">Requested new end time (UTC or offset-aware).</param>
    public void ExtendEndTime(DateTime newEndUtc)
    {
        if (Status != ReservationStatus.Confirmed)
        {
            throw new InvalidOperationException($"Chỉ có thể gia hạn lượt đặt chỗ ở trạng thái Confirmed (hiện tại: {Status}).");
        }

        if (BookingType != BookingType.Hourly)
        {
            throw new InvalidOperationException("Chỉ hỗ trợ gia hạn lượt đặt chỗ theo giờ.");
        }

        var normalizedNewEnd = newEndUtc.Kind switch
        {
            DateTimeKind.Utc => newEndUtc,
            DateTimeKind.Local => newEndUtc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(newEndUtc, DateTimeKind.Utc)
        };

        if (normalizedNewEnd <= EndTime)
        {
            throw new ArgumentException("Thời gian kết thúc mới phải lớn hơn thời gian kết thúc hiện tại.", nameof(newEndUtc));
        }

        if (normalizedNewEnd - StartTime > TimeSpan.FromHours(MaxHourlyDurationHours))
        {
            throw new InvalidOperationException($"Tổng thời lượng đặt chỗ theo giờ tối đa {MaxHourlyDurationHours / 24} ngày.");
        }

        EndTime = normalizedNewEnd;
        UpdatedAt = DateTime.UtcNow;
    }
}
