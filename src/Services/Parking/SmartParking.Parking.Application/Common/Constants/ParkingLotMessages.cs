namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>User-facing messages of the parking lot API (Vietnamese).</summary>
public static class ParkingLotMessages
{
    public const string ValidationFailed = "Dữ liệu không hợp lệ. Vui lòng kiểm tra lại.";
    public const string Forbidden = "Bạn không có quyền thực hiện thao tác này.";
    public const string InvalidInputValue = "Giá trị nhập không hợp lệ.";
    public const string UnexpectedError = "Đã có lỗi xảy ra. Vui lòng thử lại sau.";
    public const string InvalidAccessToken = "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.";
    public const string SlotNotFound = "Không tìm thấy ô đỗ.";
    public const string StaffIdInvalid = "Mã nhân viên không hợp lệ.";
    public const string StaffAssignedToLot = "Nhân viên đang được phân công tại bãi này.";
    public const string StaffOffShift = "Bạn không trong ca làm việc tại {0} nên chưa thao tác được.";
    public const string StaffNotAssignedToLot = "Nhân viên chưa được phân công tại bãi {0} ({1}). Vui lòng liên hệ quản lý bãi.";

    public const string LotNotFound = "Không tìm thấy bãi đỗ.";
    public const string CodeExists = "Mã bãi đỗ đã tồn tại.";
    public const string NameAddressExists = "Đã có bãi đỗ cùng tên tại địa chỉ này.";
    public const string StatusUnchanged = "Bãi đỗ đã ở trạng thái này.";
    public const string PenaltySlotRequiredToOpen = "Bãi phải có ít nhất 1 ô thuộc khu vực phạt trước khi mở cửa. Hãy đánh dấu một khu hoặc một dãy ô là khu vực phạt.";
    public const string CannotRemoveLastPenaltySlot = "Không thể bỏ ô phạt cuối cùng của bãi đang mở cửa.";
    public const string AlreadyInactive = "Bãi đỗ đã ngừng hoạt động.";
    public const string AlreadyActive = "Bãi đỗ đang hoạt động.";

    public const string Created = "Tạo bãi đỗ thành công.";
    public const string Updated = "Cập nhật bãi đỗ thành công.";
    public const string StatusChanged = "Đổi trạng thái bãi đỗ thành công.";
    public const string Deactivated = "Đã ngừng hoạt động bãi đỗ.";
    public const string Activated = "Đã cho bãi đỗ hoạt động lại.";
    public const string ManagerAssigned = "Đã giao bãi đỗ cho quản lý.";
    public const string ManagerRemoved = "Đã bỏ quản lý của bãi đỗ.";
    public const string ManagerIdInvalid = "Mã quản lý không hợp lệ.";
    public const string DashboardRangeInvalid = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.";
    public const string DashboardRangeTooLong = "Khoảng thống kê tối đa 366 ngày.";
    public const string DashboardExportScopeInvalid = "Phạm vi xuất báo cáo chỉ chấp nhận: all, year hoặc month.";
    public const string DashboardExportYearInvalid = "Năm báo cáo không hợp lệ.";
    public const string DashboardExportMonthInvalid = "Tháng báo cáo phải từ 1 đến 12 và không vượt quá tháng hiện tại.";
    public const string RevenuePending = "Doanh thu và kênh thanh toán sẽ có khi module thanh toán hoàn thành.";
    public const string RevenueSynced = "Doanh thu được tổng hợp trực tiếp từ Payment Service (đã trừ hoàn tiền).";

    // Field validation
    public const string CodeInvalid = "Mã bãi đỗ chỉ gồm chữ thường không dấu, số và dấu gạch nối, dài 3–50 ký tự (ví dụ: bai-xe-nguyen-hue).";
    public const string NameRequired = "Vui lòng nhập tên bãi đỗ.";
    public const string NameTooLong = "Tên bãi đỗ tối đa 150 ký tự.";
    public const string AddressRequired = "Vui lòng nhập địa chỉ bãi đỗ.";
    public const string AddressTooLong = "Địa chỉ tối đa 255 ký tự.";
    public const string DescriptionTooLong = "Mô tả tối đa 1000 ký tự.";
    public const string LatitudeRequired = "Vui lòng nhập vĩ độ.";
    public const string LatitudeInvalid = "Vĩ độ phải nằm trong khoảng -90 đến 90.";
    public const string LongitudeRequired = "Vui lòng nhập kinh độ.";
    public const string LongitudeInvalid = "Kinh độ phải nằm trong khoảng -180 đến 180.";
    public const string EntranceIncomplete = "Tọa độ cổng vào cần có đủ vĩ độ và kinh độ.";
    public const string OpeningHoursRequired = "Vui lòng nhập giờ mở cửa và giờ đóng cửa (HH:mm) hoặc chọn mở cửa 24 giờ.";
    public const string TimeInvalid = "Giờ phải có dạng HH:mm, ví dụ 06:00.";
    public const string OpenEqualsClose = "Giờ mở cửa và giờ đóng cửa không được trùng nhau.";
    public const string PhoneInvalid = "Số điện thoại không hợp lệ. Ví dụ: 0901234567 hoặc 02838123456.";
    public const string HeightLimitInvalid = "Giới hạn chiều cao phải từ 1,5 đến 5,0 mét.";
    public const string AmenityInvalid = "Tiện ích không hợp lệ. Chỉ chấp nhận: EvCharging, AccessibleSlots, Security24h, Camera.";
    public const string SearchRadiusInvalid = "Bán kính tìm kiếm phải từ 100 đến 10.000 mét.";
    public const string VehicleTypeUnsupported = "Loại phương tiện không hợp lệ. Hệ thống chỉ hỗ trợ ô tô (Car).";
    public const string StatusRequired = "Vui lòng chọn trạng thái.";
    public const string StatusInvalid = "Trạng thái phải là Open, Closed hoặc Maintenance.";
    public const string ReasonTooLong = "Lý do tối đa 500 ký tự.";
    public const string PageInvalid = "Số trang phải lớn hơn hoặc bằng 1.";
    public const string PageSizeInvalid = "Số bản ghi mỗi trang phải từ 1 đến 50.";
    public const string SearchTooLong = "Từ khóa tìm kiếm tối đa 100 ký tự.";

    // US-3.2: Filter & Sort validation messages
    public const string MinPriceNegative = "Giá tối thiểu không được âm.";
    public const string MaxPriceNegative = "Giá tối đa không được âm.";
    public const string MaxPriceLessThanMin = "Giá tối đa phải lớn hơn hoặc bằng giá tối thiểu.";
    public const string RadiusMetersInvalid = "Bán kính tìm kiếm phải lớn hơn 0 và tối đa 50.000 mét.";
    public const string UserCoordinatesIncomplete = "Tọa độ người dùng cần có đủ cả vĩ độ và kinh độ.";
    public const string UserCoordinatesRequiredForRadius = "Cần cung cấp toạ độ người dùng (userLat, userLng) khi lọc theo bán kính.";
    public const string UserCoordinatesRequiredForDistanceSort = "Cần cung cấp toạ độ người dùng (userLat, userLng) khi sắp xếp theo khoảng cách.";
    public const string UserLatitudeInvalid = "Vĩ độ người dùng phải nằm trong khoảng -90 đến 90.";
    public const string UserLongitudeInvalid = "Kinh độ người dùng phải nằm trong khoảng -180 đến 180.";
    public const string SortByInvalid = "Tiêu chí sắp xếp không hợp lệ. Chỉ chấp nhận: distance, price, available, name.";
    public const string SortOrderInvalid = "Thứ tự sắp xếp không hợp lệ. Chỉ chấp nhận: asc, desc.";
}
