using SmartParking.Parking.Application.Features.Staff;

namespace SmartParking.Parking.Application.Features.Shifts;

/// <summary>User-facing Vietnamese messages and stable business error codes for shift management.</summary>
public static class ShiftMessages
{
    public const string ShiftNotFoundCode = "SHIFT_NOT_FOUND";
    public const string ShiftTimeInvalidCode = "SHIFT_TIME_INVALID";
    public const string ShiftBreakInvalidCode = "SHIFT_BREAK_INVALID";
    public const string PositionNotFoundCode = "POSITION_NOT_FOUND";
    public const string PositionNameTakenCode = "POSITION_NAME_TAKEN";
    public const string PositionInactiveCode = "POSITION_INACTIVE";
    public const string PositionInvalidCode = "POSITION_INVALID";
    public const string ShiftNameTakenCode = "SHIFT_NAME_TAKEN";
    public const string ShiftInactiveCode = "SHIFT_INACTIVE";
    public const string ShiftAssignmentNotFoundCode = "SHIFT_ASSIGNMENT_NOT_FOUND";
    public const string ShiftOverlapCode = "SHIFT_OVERLAP";
    public const string ShiftAssignmentStartedCode = "SHIFT_ASSIGNMENT_STARTED";
    public const string ShiftDateInPastCode = "SHIFT_DATE_IN_PAST";
    public const string StaffNotOnLotCode = ManagerStaffMessages.NotOnLotCode;
    public const string AttendanceOutsideWindowCode = "ATTENDANCE_OUTSIDE_WINDOW";
    public const string AttendanceAlreadyClockedInCode = "ATTENDANCE_ALREADY_CLOCKED_IN";
    public const string AttendanceNotClockedInCode = "ATTENDANCE_NOT_CLOCKED_IN";
    public const string AttendanceAlreadyClockedOutCode = "ATTENDANCE_ALREADY_CLOCKED_OUT";
    public const string AttendanceNotFoundCode = "ATTENDANCE_NOT_FOUND";
    public const string AttendancePeriodLockedCode = "ATTENDANCE_PERIOD_LOCKED";
    public const string AttendanceTimeInvalidCode = "ATTENDANCE_TIME_INVALID";
    public const string AttendancePendingReviewCode = "ATTENDANCE_PENDING_REVIEW";
    public const string CorrectionAlreadyPendingCode = "CORRECTION_ALREADY_PENDING";
    public const string CorrectionNotFoundCode = "CORRECTION_NOT_FOUND";
    public const string CorrectionAlreadyReviewedCode = "CORRECTION_ALREADY_REVIEWED";
    public const string FaceNotEnrolledCode = "FACE_NOT_ENROLLED";
    public const string FaceEnrollmentPendingCode = "FACE_ENROLLMENT_PENDING";
    public const string FaceConsentRequiredCode = "FACE_CONSENT_REQUIRED";
    public const string FaceServiceUnavailableCode = "FACE_SERVICE_UNAVAILABLE";

    public const string ShiftNotFound = "Không tìm thấy ca làm việc.";
    public const string ShiftTimeInvalid = "Thời gian ca làm việc không hợp lệ.";
    public const string ShiftBreakInvalid = "Giờ nghỉ phải nằm trọn trong ca. Ca có nghỉ thì cần nhập giờ bắt đầu nghỉ.";
    public const string PositionNotFound = "Không tìm thấy vị trí làm việc.";
    public const string PositionNameTaken = "Tên vị trí đã có ở bãi xe này.";
    public const string PositionInactive = "Vị trí làm việc đã ngừng sử dụng.";
    public const string PositionInvalid = "Tên vị trí phải từ 1 đến 50 ký tự, thứ tự từ 0 đến 999.";
    public const string ShiftNameTaken = "Tên ca làm việc đã được sử dụng tại bãi xe này.";
    public const string ShiftInactive = "Ca làm việc đã ngừng hoạt động.";
    public const string ShiftAssignmentNotFound = "Không tìm thấy phân công ca làm việc.";
    public const string ShiftOverlap = "Nhân viên đã có ca làm việc trùng thời gian.";
    public const string ShiftAssignmentStarted = "Không thể bỏ phân công sau khi nhân viên đã vào ca.";
    public const string ShiftDateInPast = "Không thể phân công ca vào ngày đã qua.";
    public const string StaffNotOnLot = ManagerStaffMessages.NotOnLot;
    public const string AttendanceOutsideWindow = "Thao tác chấm công nằm ngoài khung giờ cho phép.";
    public const string AttendanceAlreadyClockedIn = "Nhân viên đã vào ca.";
    public const string AttendanceNotClockedIn = "Nhân viên chưa vào ca.";
    public const string AttendanceAlreadyClockedOut = "Nhân viên đã kết thúc ca.";
    public const string AttendanceNotFound = "Không tìm thấy dữ liệu chấm công.";
    public const string AttendancePeriodLocked = "Kỳ công này đã được chốt và không thể thay đổi.";
    public const string AttendanceTimeInvalid = "Thời gian chấm công không hợp lệ.";
    public const string AttendancePendingReview = "Vẫn còn dữ liệu chấm công hoặc giải trình đang chờ duyệt.";
    public const string CorrectionAlreadyPending = "Phân công này đã có giải trình đang chờ duyệt.";
    public const string CorrectionNotFound = "Không tìm thấy giải trình chấm công.";
    public const string CorrectionAlreadyReviewed = "Giải trình này đã được xử lý.";
    public const string FaceNotEnrolled = "Nhân viên chưa đăng ký khuôn mặt được duyệt.";
    public const string FaceEnrollmentPending = "Đăng ký khuôn mặt đang chờ duyệt.";
    public const string FaceConsentRequired = "Bạn cần đồng ý xử lý dữ liệu khuôn mặt.";
    public const string FaceServiceUnavailable = "Dịch vụ xác minh khuôn mặt tạm thời không khả dụng.";

    public const string ShiftCreated = "Đã tạo ca làm việc.";
    public const string ShiftUpdated = "Đã cập nhật ca làm việc.";
    public const string ShiftDeactivated = "Đã ngừng ca làm việc.";
    public const string PositionCreated = "Đã thêm vị trí làm việc.";
    public const string PositionUpdated = "Đã cập nhật vị trí làm việc.";
    public const string PositionDeactivated = "Đã ngừng sử dụng vị trí làm việc.";
    public const string AssignmentCreated = "Đã phân công ca làm việc.";
    public const string AssignmentRemoved = "Đã bỏ phân công ca làm việc.";
    public const string ClockedIn = "Đã vào ca.";
    public const string ClockedOut = "Đã kết thúc ca.";
    public const string CorrectionSubmitted = "Đã gửi giải trình chấm công.";
    public const string AttendanceApproved = "Đã duyệt chấm công.";
    public const string CorrectionApproved = "Đã duyệt giải trình chấm công.";
    public const string CorrectionRejected = "Đã từ chối giải trình chấm công.";
    public const string AttendanceTimesUpdated = "Đã sửa giờ chấm công.";
    public const string PeriodLocked = "Đã chốt kỳ công.";
    public const string FaceEnrollmentSubmitted = "Đã đăng ký khuôn mặt và gửi duyệt.";
    public const string FaceEnrollmentApproved = "Đã duyệt khuôn mặt.";
    public const string FaceEnrollmentRejected = "Đã từ chối đăng ký khuôn mặt.";
    public const string FaceEnrollmentRevoked = "Đã thu hồi đăng ký khuôn mặt.";
}
