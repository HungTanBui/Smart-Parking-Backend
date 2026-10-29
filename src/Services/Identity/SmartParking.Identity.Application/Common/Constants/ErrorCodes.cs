namespace SmartParking.Identity.Application.Common.Constants;

[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class ErrorCodes
{
    // General / Validation
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string UnexpectedError = "UNEXPECTED_ERROR";

    // Authentication Errors
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string EmailAlreadyInUse = "AUTH_EMAIL_ALREADY_IN_USE";
    public const string EmailNotVerified = "AUTH_EMAIL_NOT_VERIFIED";
    public const string EmailAlreadyVerified = "AUTH_EMAIL_ALREADY_VERIFIED";
    public const string AccountDeactivated = "AUTH_ACCOUNT_DEACTIVATED";
    public const string UserNotFound = "AUTH_USER_NOT_FOUND";
    public const string RoleNotFound = "AUTH_ROLE_NOT_FOUND";

    // Verification Code Errors
    public const string VerificationCodeInvalidOrExpired = "AUTH_CODE_INVALID_OR_EXPIRED";
    public const string VerificationCodeFailedToSend = "AUTH_CODE_SEND_FAILED";

    // Session Errors
    public const string SessionTerminated = "SESSION_TERMINATED";
    public const string SessionExpiredOrInvalid = "SESSION_EXPIRED_OR_INVALID";
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class AuthMessages
{
    // Full Name
    public const string FullNameRequired = "Full name is required.";
    public const string FullNameMinLength = "Full name must be greater than 5 characters.";
    public const string FullNameMaxLength = "Full name must not exceed 200 characters.";

    // Email
    public const string EmailRequired = "Email is required.";
    public const string EmailInvalidFormat = "Invalid email address format.";
    public const string EmailDomainNotSupported = "Only Google (@gmail.com) and Microsoft Outlook (@outlook.com, @hotmail.com, @live.com) email addresses are supported.";
    public const string EmailAlreadyInUse = "Email address is already in use.";
    public const string EmailNotVerified = "Email address has not been verified. Please verify your email before logging in.";
    public const string EmailAlreadyVerified = "Email is already verified.";

    // Password
    public const string PasswordRequired = "Password is required.";
    public const string PasswordMinLength = "Password must be at least 8 characters long.";
    public const string PasswordRequiresUppercase = "Password must contain at least one uppercase letter.";
    public const string PasswordRequiresDigit = "Password must contain at least one digit.";
    public const string PasswordRequiresSpecial = "Password must contain at least one special character.";
    public const string ConfirmPasswordRequired = "Confirm password is required.";
    public const string ConfirmPasswordMismatch = "Confirm password does not match password.";

    // Verification Code
    public const string VerificationCodeRequired = "Verification code is required.";
    public const string VerificationCodeExactLength = "Verification code must be exactly 6 digits.";
    public const string VerificationCodeNumericOnly = "Verification code must contain only numeric digits.";
    public const string VerificationCodeInvalidOrExpired = "Invalid or expired verification code.";

    // Account & Credentials
    public const string InvalidCredentials = "Invalid email or password.";
    public const string AccountDeactivated = "Your account has been deactivated. Please contact support.";
    public const string UserNotFound = "User not found.";
    public const string DefaultRoleNotFound = "Default role 'User' not found. Please ensure database is seeded.";
    public const string PasswordNotSet = "Tài khoản này được tạo bằng Google. Vui lòng đăng nhập bằng Google hoặc dùng chức năng Quên mật khẩu để tạo mật khẩu.";
    public const string ChangePasswordNotSet = "Tài khoản của bạn chưa có mật khẩu. Vui lòng dùng chức năng Quên mật khẩu để tạo mật khẩu.";

    // Google Sign-In
    public const string GoogleIdTokenRequired = "Thiếu thông tin đăng nhập Google. Vui lòng thử lại.";
    public const string GoogleTokenInvalid = "Phiên đăng nhập Google không hợp lệ hoặc đã hết hạn. Vui lòng thử lại.";
    public const string GoogleEmailNotVerified = "Email Google của bạn chưa được xác minh. Vui lòng xác minh email với Google rồi thử lại.";
    public const string GoogleLoginNotConfigured = "Đăng nhập Google chưa được cấu hình trên máy chủ. Vui lòng dùng email và mật khẩu hoặc liên hệ quản trị viên.";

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

    // Success Messages
    public const string RegistrationSuccess = "User registered successfully. Please check your email for the 6-digit verification code.";
    public const string VerificationSuccess = "Email verified successfully! You can now log in.";
    public const string ResendCodeSuccess = "A new verification code has been sent to your email.";
    public const string LoginSuccess = "Login successful.";
}
