using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Identity.Application.Common.Constants;

/// <summary>
/// Centralized machine-readable error code constants adhering to UPPER_SNAKE_CASE naming convention.
/// Acts as the single source of truth for the entire Identity service.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class ErrorCodes
{
    // General / Validation
    public const string ValidationFailed = CommonErrorCodes.ValidationError;
    public const string UnexpectedError = CommonErrorCodes.UnexpectedError;
    public const string NotFound = CommonErrorCodes.NotFound;
    public const string Conflict = CommonErrorCodes.Conflict;
    public const string Unauthorized = CommonErrorCodes.Unauthorized;
    public const string Forbidden = CommonErrorCodes.Forbidden;
    public const string BadRequest = CommonErrorCodes.BadRequest;
    public const string TooManyRequests = CommonErrorCodes.RateLimited;
    public const string ServiceUnavailable = CommonErrorCodes.ServiceUnavailable;
    public const string StorageUnavailable = "STORAGE_UNAVAILABLE";

    // Authentication Errors
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string EmailAlreadyInUse = "EMAIL_IN_USE";
    public const string EmailNotVerified = "AUTH_EMAIL_NOT_VERIFIED";
    public const string EmailAlreadyVerified = "AUTH_EMAIL_ALREADY_VERIFIED";
    public const string AccountDeactivated = "AUTH_ACCOUNT_DEACTIVATED";
    public const string AccountLocked = "AUTH_ACCOUNT_LOCKED";
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string RoleNotFound = "AUTH_ROLE_NOT_FOUND";
    public const string PasswordNotSet = "AUTH_PASSWORD_NOT_SET";

    // Verification Code Errors
    public const string VerificationCodeInvalidOrExpired = "AUTH_CODE_INVALID";
    public const string VerificationCodeFailedToSend = "AUTH_CODE_SEND_FAILED";
    public const string VerificationCodeTooManyAttempts = "AUTH_CODE_TOO_MANY_ATTEMPTS";
    public const string VerificationCodeTooManySends = "AUTH_CODE_TOO_MANY_SENDS";
    public const string VerificationCodeResendTooSoon = "AUTH_CODE_RESEND_TOO_SOON";

    // Refresh Token & External Sign-In
    public const string RefreshTokenInvalid = "AUTH_REFRESH_TOKEN_INVALID";
    public const string GoogleTokenInvalid = "AUTH_GOOGLE_TOKEN_INVALID";
    public const string GoogleNotConfigured = "AUTH_GOOGLE_NOT_CONFIGURED";
    public const string GoogleEmailNotVerified = "AUTH_GOOGLE_EMAIL_NOT_VERIFIED";
    public const string VneidTokenInvalid = "AUTH_VNEID_TOKEN_INVALID";
    public const string VneidNotConfigured = "AUTH_VNEID_NOT_CONFIGURED";
    public const string VneidTicketExpired = "AUTH_VNEID_TICKET_EXPIRED";
    public const string VneidAlreadyLinked = "AUTH_VNEID_ALREADY_LINKED";

    // Safeguards & Handover
    public const string SelfActionForbidden = "SELF_ACTION_FORBIDDEN";
    public const string HandoverRequired = "HANDOVER_REQUIRED";

    // Session Errors
    public const string SessionTerminated = "SESSION_TERMINATED";
    public const string SessionExpiredOrInvalid = "SESSION_EXPIRED_OR_INVALID";
}

/// <summary>
/// Centralized Vietnamese messages for authentication, registration, password lifecycle, and sessions.
/// Every message shown to end users is Vietnamese, ends with a period and says what to do next;
/// clients should branch on <see cref="ErrorCodes"/>, never on these texts.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class AuthMessages
{
    // Full Name
    public const string FullNameRequired = "Vui lòng nhập họ tên.";
    public const string FullNameMinLength = "Họ tên phải có ít nhất 6 ký tự.";
    public const string FullNameMaxLength = "Họ tên không được dài quá 200 ký tự.";

    // Email
    public const string EmailRequired = "Vui lòng nhập email.";
    public const string EmailInvalidFormat = "Email không đúng định dạng.";
    public const string EmailDomainNotSupported = "Chỉ hỗ trợ email Google (@gmail.com, @googlemail.com) và Microsoft (@outlook.com, @hotmail.com, @live.com, @msn.com).";
    public const string EmailAlreadyInUse = "Email này đã được sử dụng. Vui lòng dùng email khác.";
    public const string EmailNotVerified = "Email chưa được xác thực. Vui lòng xác thực email trước khi đăng nhập.";
    public const string EmailAlreadyVerified = "Email đã được xác thực trước đó.";

    // Password
    public const string PasswordRequired = "Vui lòng nhập mật khẩu.";
    public const string PasswordMinLength = "Mật khẩu phải có ít nhất 8 ký tự.";
    public const string PasswordRequiresUppercase = "Mật khẩu phải có ít nhất 1 chữ hoa.";
    public const string PasswordRequiresLowercase = "Mật khẩu phải có ít nhất 1 chữ thường.";
    public const string PasswordRequiresDigit = "Mật khẩu phải có ít nhất 1 chữ số.";
    public const string PasswordRequiresSpecial = "Mật khẩu phải có ít nhất 1 ký tự đặc biệt.";
    public const string ConfirmPasswordRequired = "Vui lòng nhập lại mật khẩu.";
    public const string ConfirmPasswordMismatch = "Mật khẩu nhập lại không khớp.";

    // Verification Code
    public const string VerificationCodeRequired = "Vui lòng nhập mã xác thực.";
    public const string VerificationCodeExactLength = "Mã xác thực phải gồm đúng 6 chữ số.";
    public const string VerificationCodeNumericOnly = "Mã xác thực chỉ được chứa chữ số.";
    public const string VerificationCodeInvalidOrExpired = "Mã xác thực không đúng hoặc đã hết hạn.";
    public const string VerificationCodeTooManyAttempts = "Mã xác thực đã bị vô hiệu hóa do nhập sai quá nhiều lần. Vui lòng yêu cầu mã mới.";

    // Account & Credentials
    public const string InvalidCredentials = "Email hoặc mật khẩu không chính xác.";
    public const string AccountDeactivated = "Tài khoản của bạn đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.";
    public const string AccountLocked = "Tài khoản đã bị tạm khóa do nhập sai nhiều lần. Vui lòng thử lại sau 15 phút.";
    public const string UserNotFound = "Không tìm thấy tài khoản.";
    public const string DefaultRoleNotFound = "Hệ thống chưa sẵn sàng để tạo tài khoản. Vui lòng thử lại sau hoặc liên hệ quản trị viên.";
    public const string RoleNotFound = "Không tìm thấy vai trò.";
    public const string PasswordNotSet = "Tài khoản này được tạo bằng Google hoặc VNeID và chưa có mật khẩu. Vui lòng đăng nhập bằng Google/VNeID hoặc dùng Quên mật khẩu để đặt mật khẩu.";
    public const string ChangePasswordNotSet = "Tài khoản của bạn chưa có mật khẩu. Vui lòng dùng Quên mật khẩu để đặt mật khẩu.";

    // Google Sign-In
    public const string GoogleIdTokenRequired = "Thiếu thông tin đăng nhập Google. Vui lòng thử lại.";
    public const string GoogleTokenInvalid = "Phiên đăng nhập Google không hợp lệ hoặc đã hết hạn. Vui lòng thử lại.";
    public const string GoogleEmailNotVerified = "Email Google của bạn chưa được xác thực. Vui lòng xác thực email với Google rồi thử lại.";
    public const string GoogleLoginNotConfigured = "Đăng nhập Google chưa được cấu hình trên máy chủ. Vui lòng đăng nhập bằng email và mật khẩu, hoặc liên hệ quản trị viên.";

    // Refresh Token
    public const string RefreshTokenRequired = "Thiếu mã làm mới phiên đăng nhập. Vui lòng đăng nhập lại.";
    public const string RefreshTokenInvalid = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";

    // Session
    public const string SessionTerminated = "Tài khoản của bạn đã được đăng nhập từ một thiết bị hoặc vị trí khác. Phiên làm việc này đã kết thúc.";
    public const string UnauthorizedAccess = "Bạn chưa đăng nhập hoặc phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";
    public const string ForbiddenAccess = "Bạn không có quyền thực hiện thao tác này.";

    // VNeID Sign-In
    public const string VneidCodeRequired = "Thiếu thông tin đăng nhập VNeID. Vui lòng thử lại.";
    public const string VneidTokenInvalid = "Phiên đăng nhập VNeID không hợp lệ hoặc đã hết hạn. Vui lòng thử lại.";
    public const string VneidLoginNotConfigured = "Đăng nhập VNeID chưa được cấu hình trên máy chủ. Vui lòng dùng cách đăng nhập khác.";
    public const string VneidTicketExpired = "Phiên đăng nhập VNeID đã hết hạn. Vui lòng đăng nhập VNeID lại.";
    public const string VneidEmailRequired = "Vui lòng thiết lập email cho tài khoản SPACEIN.";
    public const string VneidEmailCodeSent = "Đã gửi mã xác minh 6 số tới email của bạn.";
    public const string VneidEmailCodeInvalid = "Mã xác minh không đúng hoặc đã hết hạn.";
    public const string VneidEmailCodeTooManyAttempts = "Nhập sai mã quá 5 lần. Vui lòng đăng nhập VNeID lại.";
    public const string VneidEmailCodeResendWait = "Vui lòng chờ {0} giây rồi gửi lại mã.";
    public const string VneidEmailCodeTooManySends = "Đã gửi mã quá 5 lần. Vui lòng đăng nhập VNeID lại.";
    public const string TooManyRequests = "Thao tác quá nhanh. Vui lòng thử lại sau ít phút.";
    public const string VneidAlreadyLinked = "Tài khoản VNeID này đã liên kết với một tài khoản khác.";
    public const string VneidLinkedSuccess = "Đã liên kết VNeID với tài khoản.";

    // Success Messages
    public const string RegistrationSuccess = "Đăng ký thành công. Vui lòng kiểm tra email để lấy mã xác thực 6 số.";
    public const string VerificationSuccess = "Xác thực email thành công. Bạn có thể đăng nhập ngay.";
    public const string ResendCodeSuccess = "Đã gửi mã xác thực mới tới email của bạn.";
    public const string LoginSuccess = "Đăng nhập thành công.";
    public const string TokenRefreshSuccess = "Đã làm mới phiên đăng nhập.";
    public const string PasswordResetCodeSent = "Nếu email đã đăng ký, mã đặt lại mật khẩu đã được gửi tới email đó.";
    public const string PasswordResetCodeValid = "Mã xác thực hợp lệ.";
    public const string PasswordResetSuccess = "Đặt lại mật khẩu thành công. Bạn có thể đăng nhập bằng mật khẩu mới.";
    public const string PasswordChangeSuccess = "Đổi mật khẩu thành công.";
    public const string LogoutSuccess = "Đăng xuất thành công.";
}

/// <summary>
/// Centralized Vietnamese messages for user profile management and password changes.
/// </summary>
public static class UserMessages
{
    public const string ProfileRetrievedSuccess = "Lấy thông tin tài khoản thành công.";
    public const string ProfileUpdatedSuccess = "Cập nhật thông tin tài khoản thành công.";
    public const string StaffListRetrievedSuccess = "Lấy danh sách nhân viên vận hành thành công.";
    public const string StaffProfileUpdatedSuccess = "Cập nhật thông tin nhân viên thành công.";
    public const string OnlyStaffCanBeManaged = "Quản lý bãi chỉ được cập nhật tài khoản nhân viên.";
    public const string InvalidAvatarUrl = "Đường dẫn ảnh đại diện phải là liên kết HTTPS hợp lệ.";
    public const string UnsupportedImageFormat = "Định dạng ảnh không được hỗ trợ. Vui lòng dùng ảnh JPEG, PNG, GIF hoặc WebP.";
    public const string ImageStorageFailed = "Chưa lưu được ảnh lúc này. Vui lòng thử lại sau.";
    public const string InvalidAvatarData = "Dữ liệu ảnh đại diện không hợp lệ. Vui lòng chọn lại ảnh.";
    public const string AvatarTooLarge = "Ảnh đại diện không được lớn hơn 5 MB.";
    public const string FullNameMinLength = "Họ tên phải có ít nhất 2 ký tự.";
    public const string PhoneNumberInvalid = "Số điện thoại phải gồm 8 đến 15 chữ số.";
    public const string EmailMaxLength = "Email không được dài quá 256 ký tự.";
    public const string UserIdRequired = "Thiếu mã tài khoản. Vui lòng đăng nhập lại.";
    public const string CurrentPasswordRequired = "Vui lòng nhập mật khẩu hiện tại.";
    public const string CurrentPasswordIncorrect = "Mật khẩu hiện tại không chính xác.";
    public const string NewPasswordCannotBeSame = "Mật khẩu mới phải khác mật khẩu hiện tại.";
    public const string PasswordChangeSuccess = "Đổi mật khẩu thành công.";
}

/// <summary>
/// Centralized Vietnamese messages for administrative account management operations and safeguards.
/// </summary>
public static class AdminUserMessages
{
    public const string UserListRetrievedSuccess = "Lấy danh sách tài khoản thành công.";
    public const string ManagerListRetrievedSuccess = "Lấy danh sách quản lý bãi thành công.";
    public const string UserStatsRetrievedSuccess = "Lấy thống kê tài khoản thành công.";
    public const string UserDetailsRetrievedSuccess = "Lấy thông tin tài khoản thành công.";
    public const string UserCreatedSuccess = "Tạo tài khoản thành công.";
    public const string UserRoleUpdatedSuccess = "Cập nhật vai trò thành công.";
    public const string UserActivatedSuccess = "Đã kích hoạt tài khoản.";
    public const string UserDeactivatedSuccess = "Đã vô hiệu hóa tài khoản.";
    public const string UserDeletedSuccess = "Đã xóa tài khoản.";
    public const string UserIdRequired = "Thiếu mã tài khoản.";
    public const string RoleRequired = "Vui lòng chọn vai trò.";
    public const string RoleInvalid = "Vai trò phải là một trong: admin, manager, staff, user.";
    public const string SelfDeletionForbidden = "Bạn không thể xóa tài khoản quản trị của chính mình.";
    public const string SelfDeactivationForbidden = "Bạn không thể vô hiệu hóa tài khoản quản trị của chính mình.";
    public const string SelfDemotionForbidden = "Bạn không thể hạ vai trò quản trị của chính mình khi đang đăng nhập.";
    public const string HandoverRequired = "Cần bàn giao công việc trước khi xóa tài khoản này.";
}

/// <summary>
/// Centralized Vietnamese messages produced by the global exception handler and request binding.
/// </summary>
public static class CommonMessages
{
    public const string ValidationFailed = "Dữ liệu không hợp lệ. Vui lòng kiểm tra lại.";
    public const string InvalidInputValue = "Giá trị nhập không hợp lệ.";
    public const string NotImplemented = "Chức năng này chưa được hỗ trợ.";
    public const string DatabaseOperationFailed = "Không lưu được dữ liệu. Vui lòng kiểm tra lại thông tin và thử lại.";
    public const string UnexpectedError = "Đã có lỗi xảy ra. Vui lòng thử lại sau.";
}
