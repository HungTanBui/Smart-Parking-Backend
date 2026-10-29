namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>User-facing messages (Vietnamese) for the lot owner's staff actions.</summary>
public static class ManagerStaffMessages
{
    public const string NotEligibleCode = "STAFF_NOT_ELIGIBLE";
    public const string NotOnLotCode = "STAFF_NOT_ON_LOT";

    public const string StaffRequired = "Vui lòng chọn nhân viên.";
    public const string NoteTooLong = "Ghi chú tối đa 500 ký tự.";
    public const string NotEligible = "Tài khoản này không phải nhân viên đang hoạt động, không thể phân công.";
    public const string AlreadyAssigned = "Nhân viên này đang trực ở một bãi khác. Chọn người khác hoặc nhờ Admin gỡ trước.";
    public const string NotOnLot = "Nhân viên này không trực ở bãi của bạn.";
    public const string IdentityUnavailable = "Chưa tải được thông tin nhân viên. Vui lòng thử lại sau.";
    public const string Assigned = "Đã phân công nhân viên.";
    public const string NoteUpdated = "Đã cập nhật ghi chú.";
}
