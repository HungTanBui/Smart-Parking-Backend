namespace SmartParking.Session.Application.Common.Constants;

/// <summary>
/// Error codes of the fee estimate API (GET /api/v1/sessions/fee-estimate). Navi reads LOT_NOT_FOUND.
/// </summary>
public static class FeeEstimateErrorCodes
{
    public const string LotNotFound = "LOT_NOT_FOUND";
}

/// <summary>
/// Messages of the fee estimate API (GET /api/v1/sessions/fee-estimate).
/// </summary>
public static class FeeEstimateMessages
{
    public const string Success = "Ước tính phí gửi xe thành công.";
    public const string LotNotFound = "Không tìm thấy bãi đỗ xe hoặc bãi đã ngừng hoạt động.";
    public const string LotIdRequired = "Vui lòng chọn bãi đỗ xe.";
    public const string EntryTimeInvalid = "Giờ vào không hợp lệ. Dùng định dạng ISO 8601, ví dụ 2026-11-05T01:00:00Z.";
    public const string ExitTimeInvalid = "Giờ ra không hợp lệ. Dùng định dạng ISO 8601, ví dụ 2026-11-05T03:00:00Z.";
    public const string ExitMustBeAfterEntry = "Giờ ra phải sau giờ vào.";
    public const string TimeOutOfRange = "Giờ vào và giờ ra phải nằm trong khoảng năm 2000 đến 2100.";
    public const string DurationTooLong = "Chỉ ước tính được tối đa 7 ngày gửi xe.";
    public const string ParkingUnavailable = "Chưa lấy được bảng giá của bãi. Vui lòng thử lại sau ít phút.";
}
