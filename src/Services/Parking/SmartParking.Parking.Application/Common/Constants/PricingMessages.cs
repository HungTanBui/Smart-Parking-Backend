namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>User-facing messages of the pricing API (Vietnamese).</summary>
public static class PricingMessages
{
    public const string PricingNotFound = "Bãi đỗ chưa có bảng giá.";
    public const string PricingUpdated = "Đã tạo phiên bản bảng giá mới.";
    public const string VersionConflict = "Bảng giá vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.";

    public const string FieldRequired = "Vui lòng nhập đủ các trường của bảng giá.";
    public const string PriceInvalid = "Giá phải là số nguyên VND từ 0 đến 1.000.000.000.";
    public const string MinutesInvalid = "Số phút phải lớn hơn 0 và không quá {MaxValue}.";
    public const string FirstBlockTooLong = "Block đầu phải ngắn hơn 1440 phút (24 giờ).";
    public const string MultiplierInvalid = "Hệ số giá động tối đa phải từ 1,0 đến 1,5 (BR-PAY-05).";
    public const string TimeInvalid = "Giờ phải có dạng HH:mm, ví dụ 22:00.";
    public const string OvernightSameTime = "Giờ bắt đầu và giờ kết thúc qua đêm không được trùng nhau.";
    public const string PeakSameTime = "Giờ bắt đầu và giờ kết thúc cao điểm không được trùng nhau.";
    public const string TriggerMultiplierInvalid = "Hệ số giờ cao điểm và hệ số khi bãi gần đầy phải từ 1,0 đến 1,5.";
    public const string SecondPeakIncomplete = "Khung cao điểm thứ hai cần đủ giờ bắt đầu và giờ kết thúc, hoặc bỏ trống cả hai.";
    public const string OccupancyThresholdInvalid = "Ngưỡng lấp đầy để tăng giá phải là số nguyên từ 70 đến 95 (%).";
    public const string EffectiveFromInPast = "Thời điểm áp dụng không được ở quá khứ. Bỏ trống để áp dụng ngay.";
}
