namespace SmartParking.Workforce.Application.Features.Payroll;

/// <summary>User-facing Vietnamese messages and stable error codes of payroll, overtime, leave and shift swaps.</summary>
public static class PayrollMessages
{
    public const string RuleSetNotFoundCode = "PAYROLL_RULES_NOT_FOUND";
    public const string RuleSetExistsCode = "PAYROLL_RULES_EXIST";
    public const string GradeNotFoundCode = "PAY_GRADE_NOT_FOUND";
    public const string GradeCodeTakenCode = "PAY_GRADE_CODE_TAKEN";
    public const string BelowMinimumWageCode = "PAY_BELOW_MINIMUM_WAGE";
    public const string HolidayExistsCode = "HOLIDAY_EXISTS";
    public const string HolidayNotFoundCode = "HOLIDAY_NOT_FOUND";
    public const string StaffNotOnLotCode = "STAFF_NOT_ON_LOT";
    public const string PeriodExistsCode = "PAYROLL_PERIOD_EXISTS";
    public const string PeriodNotFoundCode = "PAYROLL_PERIOD_NOT_FOUND";
    public const string PeriodNotLockedCode = "PAYROLL_ATTENDANCE_NOT_LOCKED";
    public const string PeriodStateCode = "PAYROLL_PERIOD_STATE";
    public const string PeriodNotOverCode = "PAYROLL_MONTH_NOT_OVER";
    public const string PayslipNotFoundCode = "PAYSLIP_NOT_FOUND";
    public const string DeductionTooHighCode = "PAYROLL_DEDUCTION_TOO_HIGH";
    public const string OvertimeNotFoundCode = "OVERTIME_NOT_FOUND";
    public const string OvertimeWindowCode = "OVERTIME_WINDOW_INVALID";
    public const string OvertimeOverlapCode = "OVERTIME_OVERLAP";
    public const string OvertimeCapCode = "OVERTIME_CAP_EXCEEDED";
    public const string RequestReviewedCode = "REQUEST_ALREADY_REVIEWED";
    public const string LeaveNotFoundCode = "LEAVE_NOT_FOUND";
    public const string LeaveNoWorkingDayCode = "LEAVE_NO_WORKING_DAY";
    public const string LeaveOverlapCode = "LEAVE_OVERLAP";
    public const string LeaveBalanceCode = "LEAVE_BALANCE_EXCEEDED";
    public const string LeaveLimitCode = "LEAVE_LIMIT_EXCEEDED";
    public const string LeaveReplacementNotAffectedCode = "LEAVE_REPLACEMENT_NOT_AFFECTED";
    public const string SwapNotFoundCode = "SHIFT_SWAP_NOT_FOUND";
    public const string SwapInvalidCode = "SHIFT_SWAP_INVALID";
    public const string SwapBusyCode = "SHIFT_SWAP_BUSY";

    public const string RuleSetNotFound = "Chưa có bộ tham số luật áp dụng cho tháng này.";
    public const string RuleSetExists = "Đã có bộ tham số luật bắt đầu từ ngày này.";
    public const string GradeNotFound = "Không tìm thấy bậc lương.";
    public const string GradeCodeTaken = "Mã bậc lương đã tồn tại.";
    public const string BelowMinimumWage = "Mức lương thấp hơn lương tối thiểu vùng của bãi.";
    public const string HolidayExists = "Ngày này đã là ngày lễ.";

    /// <summary>A yearly day off on 29 February.</summary>
    public const string YearlyLeapDay = "Ngày 29/02 không có ở mọi năm nên không đặt lặp lại hằng năm được.";
    public const string HolidayNotFound = "Không tìm thấy ngày lễ.";
    public const string StaffNotOnLot = "Nhân viên này không trực ở bãi của bạn.";
    public const string PeriodExists = "Tháng này đã có bảng lương.";
    public const string PeriodNotFound = "Không tìm thấy bảng lương.";
    public const string PeriodNotLocked = "Cần chốt kỳ công của cả tháng trước khi tính lương.";
    public const string PeriodState = "Bảng lương không ở trạng thái cho phép thao tác này.";
    public const string PeriodNotOver = "Chỉ tính lương cho tháng đã kết thúc.";
    public const string PayslipNotFound = "Không tìm thấy phiếu lương.";
    public const string DeductionTooHigh = "Khoản khấu trừ bồi thường không được vượt quá 30% lương thực trả sau bảo hiểm và thuế.";
    public const string OvertimeNotFound = "Không tìm thấy đơn làm thêm giờ.";
    public const string OvertimeWindow = "Giờ làm thêm phải nằm ngay trước hoặc sau ca, trong vòng 4 giờ, và dài tối đa 4 giờ.";
    public const string OvertimeOverlap = "Ca này đã có đơn làm thêm giờ trùng thời gian.";
    public const string OvertimeCap = "Vượt giới hạn làm thêm giờ (40 giờ/tháng, 200 giờ/năm).";
    public const string RequestReviewed = "Đơn này đã được xử lý.";
    public const string LeaveNotFound = "Không tìm thấy đơn nghỉ.";
    public const string LeaveNoWorkingDay = "Khoảng ngày nghỉ không có ngày làm việc nào.";
    public const string LeaveOverlap = "Bạn đã có đơn nghỉ trùng khoảng ngày này.";
    public const string LeaveBalance = "Số ngày phép năm còn lại không đủ.";
    public const string LeaveLimit = "Loại nghỉ này vượt số ngày có lương luật cho phép.";
    public const string LeaveReplacementNotAffected = "Phân công ca không nằm trong danh sách ca bị ảnh hưởng của đơn nghỉ này.";
    public const string SwapNotFound = "Không tìm thấy yêu cầu đổi ca.";
    public const string SwapInvalid = "Chỉ đổi được ca chưa bắt đầu, của hai nhân viên cùng bãi.";
    public const string SwapBusy = "Sau khi đổi, một người sẽ có hai ca trùng giờ.";
    public const string NoteRequired = "Vui lòng nhập lý do (1–500 ký tự).";
}
