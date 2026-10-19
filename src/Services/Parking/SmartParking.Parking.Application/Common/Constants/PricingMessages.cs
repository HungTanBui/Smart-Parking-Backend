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
    public const string EffectiveFromInPast = "Thời điểm áp dụng không được ở quá khứ. Bỏ trống để áp dụng ngay.";
}
