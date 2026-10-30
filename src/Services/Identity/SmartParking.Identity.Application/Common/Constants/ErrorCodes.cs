namespace SmartParking.Identity.Application.Common.Constants;

/// <summary>
/// Centralized machine-readable error code constants adhering to UPPER_SNAKE_CASE naming convention.
/// Acts as the single source of truth for the entire Identity service.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class ErrorCodes
{
    // General / Validation
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string UnexpectedError = "UNEXPECTED_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string BadRequest = "BAD_REQUEST";
    public const string TooManyRequests = "TOO_MANY_REQUESTS";
    public const string ServiceUnavailable = "SERVICE_UNAVAILABLE";
    public const string StorageUnavailable = "STORAGE_UNAVAILABLE";

    // Authentication Errors
    public const string InvalidCredentials = "AUTH_INVALID_CREDENTIALS";
    public const string EmailAlreadyInUse = "AUTH_EMAIL_ALREADY_IN_USE";
    public const string EmailNotVerified = "AUTH_EMAIL_NOT_VERIFIED";
    public const string EmailAlreadyVerified = "AUTH_EMAIL_ALREADY_VERIFIED";
    public const string AccountDeactivated = "AUTH_ACCOUNT_DEACTIVATED";
    public const string AccountLocked = "AUTH_ACCOUNT_LOCKED";
    public const string UserNotFound = "AUTH_USER_NOT_FOUND";
    public const string RoleNotFound = "AUTH_ROLE_NOT_FOUND";
    public const string PasswordNotSet = "AUTH_PASSWORD_NOT_SET";

    // Verification Code Errors
    public const string VerificationCodeInvalidOrExpired = "AUTH_CODE_INVALID_OR_EXPIRED";
    public const string VerificationCodeFailedToSend = "AUTH_CODE_SEND_FAILED";

    // Refresh Token & External Sign-In
    public const string RefreshTokenInvalid = "AUTH_REFRESH_TOKEN_INVALID";
    public const string GoogleTokenInvalid = "AUTH_GOOGLE_TOKEN_INVALID";
    public const string GoogleNotConfigured = "AUTH_GOOGLE_NOT_CONFIGURED";
    public const string GoogleEmailNotVerified = "AUTH_GOOGLE_EMAIL_NOT_VERIFIED";

    // Safeguards & Handover
    public const string SelfActionForbidden = "SELF_ACTION_FORBIDDEN";
    public const string HandoverRequired = "HANDOVER_REQUIRED";

    // Session Errors
    public const string SessionTerminated = "SESSION_TERMINATED";
    public const string SessionExpiredOrInvalid = "SESSION_EXPIRED_OR_INVALID";
}

/// <summary>
/// Centralized English messages for authentication, registration, password lifecycle, and sessions.
/// </summary>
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
    public const string EmailDomainNotSupported = "Only Google (@gmail.com, @googlemail.com) and Microsoft Outlook (@outlook.com, @hotmail.com, @live.com, @msn.com) email addresses are supported.";
    public const string EmailAlreadyInUse = "Email address is already in use.";
    public const string EmailNotVerified = "Email address has not been verified. Please verify your email before logging in.";
    public const string EmailAlreadyVerified = "Email is already verified.";

    // Password
    public const string PasswordRequired = "Password is required.";
    public const string PasswordMinLength = "Password must be at least 8 characters long.";
    public const string PasswordRequiresUppercase = "Password must contain at least one uppercase letter.";
    public const string PasswordRequiresLowercase = "Password must contain at least one lowercase letter.";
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
    public const string AccountLocked = "Your account has been temporarily locked due to too many failed attempts. Please try again after 15 minutes.";
    public const string UserNotFound = "User not found.";
    public const string DefaultRoleNotFound = "Default role 'User' not found. Please ensure database is seeded.";
    public const string RoleNotFound = "Role not found.";
    public const string PasswordNotSet = "This account was created via Google Sign-In. Please sign in with Google or use the Forgot Password feature to set a password.";
    public const string ChangePasswordNotSet = "Your account does not have a password set. Please use the Forgot Password feature to set a password.";

    // Google Sign-In
    public const string GoogleIdTokenRequired = "Google authentication token is required. Please try again.";
    public const string GoogleTokenInvalid = "The Google sign-in session is invalid or has expired. Please try again.";
    public const string GoogleEmailNotVerified = "Your Google email address has not been verified. Please verify your email with Google and try again.";
    public const string GoogleLoginNotConfigured = "Google Sign-In is not configured on the server. Please sign in with your email and password, or contact an administrator.";

    // Refresh Token
    public const string RefreshTokenInvalid = "Refresh token is invalid or expired.";

    // Session
    public const string SessionTerminated = "Your account has been logged in from another device or location. This session has been terminated.";
    public const string UnauthorizedAccess = "Authentication token is missing, invalid, or expired. Please log in.";
    public const string ForbiddenAccess = "You do not have permission to access this resource.";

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
    public const string PasswordResetCodeSent = "Password reset verification code has been sent to your email.";
    public const string PasswordResetCodeValid = "Verification code is valid.";
    public const string PasswordResetSuccess = "Password has been reset successfully. You can now log in with your new password.";
    public const string PasswordChangeSuccess = "Password has been changed successfully.";
    public const string LogoutSuccess = "Logged out successfully.";
}

/// <summary>
/// Centralized English messages for user profile management and password changes.
/// </summary>
public static class UserMessages
{
    public const string ProfileRetrievedSuccess = "User profile retrieved successfully.";
    public const string ProfileUpdatedSuccess = "User profile updated successfully.";
    public const string StaffListRetrievedSuccess = "Operational staff list retrieved successfully.";
    public const string StaffProfileUpdatedSuccess = "Staff profile updated successfully.";
    public const string OnlyStaffCanBeManaged = "Managers are only allowed to update Staff accounts.";
    public const string InvalidAvatarUrl = "Avatar URL must be a valid secure HTTPS link.";
    public const string UnsupportedImageFormat = "Invalid or unsupported image format. Only JPEG, PNG, GIF, and WebP are allowed.";
    public const string ImageStorageFailed = "Unable to process image storage at this time. Please try again later.";
    public const string CurrentPasswordIncorrect = "Current password is incorrect.";
    public const string NewPasswordCannotBeSame = "New password cannot be the same as current password.";
    public const string PasswordChangeSuccess = "Password has been changed successfully.";
}

/// <summary>
/// Centralized English messages for administrative account management operations and safeguards.
/// </summary>
public static class AdminUserMessages
{
    public const string UserListRetrievedSuccess = "User accounts retrieved successfully.";
    public const string ManagerListRetrievedSuccess = "Manager accounts retrieved successfully.";
    public const string UserStatsRetrievedSuccess = "User statistics retrieved successfully.";
    public const string UserDetailsRetrievedSuccess = "User account profile retrieved successfully.";
    public const string UserCreatedSuccess = "User account created successfully.";
    public const string UserRoleUpdatedSuccess = "User role updated successfully.";
    public const string UserActivatedSuccess = "User account activated successfully.";
    public const string UserDeactivatedSuccess = "User account deactivated successfully.";
    public const string UserDeletedSuccess = "User account deleted successfully.";
    public const string SelfDeletionForbidden = "You cannot delete your own active administrator account.";
    public const string SelfDeactivationForbidden = "You cannot deactivate your own active administrator account.";
    public const string SelfDemotionForbidden = "You cannot demote your own administrator role while signed in.";
    public const string HandoverRequired = "Workload handover is required before deleting this account.";
}
