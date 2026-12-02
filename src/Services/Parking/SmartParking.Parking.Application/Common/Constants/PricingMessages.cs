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
    public const string TriggerMultiplierInvalid = "Hệ số giờ cao điểm phải từ 1,0 đến 1,5.";
    public const string SecondPeakIncomplete = "Khung cao điểm thứ hai cần đủ giờ bắt đầu và giờ kết thúc, hoặc bỏ trống cả hai.";
    public const string EffectiveFromInPast = "Thời điểm áp dụng không được ở quá khứ. Bỏ trống để áp dụng ngay.";
    public const string PeakWindowsTooMany = "Tối đa 10 khung giờ cao điểm.";
    public const string PeakWindowDaysRequired = "Mỗi khung giờ cao điểm cần chọn ít nhất một ngày.";
    public const string PeakWindowDaysInvalid = "Ngày áp dụng phải từ 1 (thứ 2) đến 7 (chủ nhật), không trùng nhau.";
    public const string PeakWindowMultiplierInvalid = "Hệ số của khung giờ cao điểm phải từ 1,0 đến 1,5.";
    public const string PeakWindowMultiplierDecimals = "Hệ số của khung giờ cao điểm có tối đa 2 chữ số thập phân, ví dụ 1,25.";
    public const string PeakScheduleClientOutdated = "Bãi này đang dùng lịch giờ cao điểm theo tuần. Vui lòng tải lại trang (Ctrl + F5) rồi sửa giờ cao điểm.";
    public const string PeakLegacyWindowPastMidnight = "Khung giờ cao điểm qua nửa đêm chỉ áp dụng thứ 2 – thứ 6 cần nhập bằng lịch giờ cao điểm theo tuần (peakWindows).";
    public const string PeakWindowsOverlap = "Khung giờ {0} và khung giờ {1} trùng nhau vào {2} ({3} – {4}). Hãy tách giờ hoặc ngày để không chồng lên nhau.";
    public const string PricingUnchanged = "Bảng giá mới giống hệt bảng giá đang áp dụng vào thời điểm đó. Hãy thay đổi ít nhất một mục.";
}

/// <summary>Error codes of tariff rules (kept apart from the Vietnamese messages).</summary>
public static class PricingErrorCodes
{
    public const string PricingUnchanged = "PRICING_UNCHANGED";
    public const string PeakScheduleClientOutdated = "PEAK_SCHEDULE_CLIENT_OUTDATED";
    public const string PeakLegacyWindowPastMidnight = "PEAK_LEGACY_WINDOW_PAST_MIDNIGHT";
}
