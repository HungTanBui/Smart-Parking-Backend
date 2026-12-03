namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>User-facing messages of the parking policy API (Vietnamese).</summary>
public static class ParkingPolicyMessages
{
    public const string PolicyVersionOutdated = "Chính sách bãi đỗ vừa được cập nhật. Vui lòng đọc lại và đồng ý phiên bản mới.";
    public const string DraftNotFound = "Chưa có bản nháp chính sách để công bố.";
    public const string PolicyVersionNotFound = "Không tìm thấy phiên bản chính sách này.";
    public const string ConcurrentUpdate = "Chính sách bãi đỗ vừa được thay đổi bởi thao tác khác. Vui lòng tải lại và thử lại.";

    public const string Accepted = "Đã ghi nhận bạn đồng ý chính sách bãi đỗ.";
    public const string DraftSaved = "Đã lưu bản nháp chính sách bãi đỗ.";
    public const string Published = "Đã công bố chính sách bãi đỗ mới.";
    public const string ResetToDefault = "Bãi đỗ đã chuyển về dùng chính sách SPACEIN mặc định.";
    public const string DraftDiscarded = "Đã bỏ bản nháp chính sách bãi đỗ.";

    public const string PolicyVersionRequired = "Vui lòng chọn phiên bản chính sách cần đồng ý.";
    public const string TitleRequired = "Vui lòng nhập tiêu đề chính sách.";
    public const string TitleTooLong = "Tiêu đề chính sách tối đa 200 ký tự.";
    public const string ClausesRequired = "Chính sách cần ít nhất 1 điều khoản.";
    public const string TooManyClauses = "Chính sách tối đa 30 điều khoản.";
    public const string ClauseRequired = "Điều khoản không được để trống.";
    public const string ClauseTitleRequired = "Vui lòng nhập tiêu đề điều khoản.";
    public const string ClauseTitleTooLong = "Tiêu đề điều khoản tối đa 200 ký tự.";
    public const string ClauseBodyRequired = "Vui lòng nhập nội dung điều khoản.";
    public const string ClauseBodyTooLong = "Nội dung điều khoản tối đa 2000 ký tự.";
    public const string ControlCharacters = "Nội dung chứa ký tự điều khiển không hợp lệ.";
}
