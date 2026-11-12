namespace SmartParking.Vehicle.Application.Common.Constants;

public static class VehicleMessages
{
    // Plate & vehicle data
    public const string PlateRequired = "Biển số xe không được để trống.";
    public const string PlateInvalid = "Biển số không hợp lệ (ví dụ đúng: 51H-123.45).";
    public const string VehicleTypeUnsupported = "Hiện hệ thống chỉ hỗ trợ ô tô.";
    public const string EngineTypeInvalid = "Loại động cơ không hợp lệ (ev, gas/oil, hybrid, diesel).";
    public const string BrandMaxLength = "Hãng xe không được vượt quá 50 ký tự.";
    public const string ModelMaxLength = "Dòng xe không được vượt quá 50 ký tự.";
    public const string CustomNameMaxLength = "Tên gợi nhớ không được vượt quá 100 ký tự.";
    public const string ColorMaxLength = "Màu xe không được vượt quá 50 ký tự.";

    // Business rules
    public const string PlateAlreadyRegisteredByYou = "Bạn đã đăng ký xe với biển số này.";
    public const string PlateRegisteredByAnotherAccount = "Biển số này đã được đăng ký bởi một tài khoản khác.";
    public const string MaxVehiclesReached = "Bạn chỉ được đăng ký tối đa {0} xe.";
    public const string VehicleNotFound = "Không tìm thấy xe.";
    public const string VehicleInUse = "Không thể xóa xe đang có đặt chỗ, phiên đỗ hoặc vé tháng còn hiệu lực.";

    // Vehicle sharing (BR-VEH-03)
    public const string UserNotFound = "Không tìm thấy người dùng với email này trong hệ thống.";
    public const string OnlyUserRoleAllowed = "Chỉ có thể chia sẻ quyền sử dụng xe cho tài khoản người dùng (User).";
    public const string CannotShareToSelf = "Không thể chia sẻ xe cho chính mình.";
    public const string VehicleAlreadySharedWithUser = "Người dùng này đã được chia sẻ quyền sử dụng xe.";
    public const string MaxSharesReached = "Xe đã đạt giới hạn tối đa người dùng được chia sẻ (tối đa 5 người).";
    public const string VehicleShareNotFound = "Không tìm thấy thông tin chia sẻ xe.";
    public const string SharedUserCannotManageVehicle = "Người dùng được chia sẻ không có quyền chỉnh sửa hoặc quản lý phương tiện này.";

    // Images
    public const string ImageInvalid = "Ảnh phải là JPG hoặc PNG và không quá 5MB.";
    public const string ImageNotFound = "Không tìm thấy ảnh xe.";
    public const string ImageStorageNotConfigured = "Chức năng ảnh xe chưa được cấu hình.";
    public const string ImageStorageUnavailable = "Không xử lý được ảnh xe lúc này. Vui lòng thử lại sau.";

    // Certificate (OCR)
    public const string CertificateRequired = "Tệp ảnh giấy đăng ký xe (cà-vẹt) không được để trống.";
    public const string CertificateInvalid = "Ảnh cà-vẹt phải là JPG hoặc PNG và không quá 5MB.";
    public const string CertificateUnreadable = "Không đọc được thông tin từ ảnh cà-vẹt, vui lòng nhập tay.";

    public const string OcrServiceUnavailable = "Dịch vụ đọc giấy đăng ký xe đang bận, vui lòng thử lại sau hoặc nhập tay.";

    // General
    public const string Unauthenticated = "Bạn chưa đăng nhập.";
    public const string InvalidInputValue = "Giá trị nhập không hợp lệ.";
    public const string ValidationFailed = "Dữ liệu không hợp lệ.";
    public const string UnexpectedError = "Đã xảy ra lỗi trong quá trình xử lý yêu cầu. Vui lòng thử lại sau.";
}
