using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Identity.Application.Common.Constants;

/// <summary>
/// Centralized machine-readable error code constants and message imports.
/// Follows Phương án 2: UPPER_SNAKE_CASE naming convention (CODE_... and MSG_...).
/// Acts as the single source of truth (Entry Point) for the entire Identity service.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2068:Hardcoded credentials", Justification = "Error and validation message constants")]
public static class ErrorCodes
{
    // ==========================================
    // 1. MÃ LỖI ĐỊNH DANH (MACHINE-READABLE ERROR CODES - UPPER_SNAKE_CASE)
    // ==========================================
    // General / Validation
    public const string CODE_VALIDATION_FAILED = CommonErrorCodes.ValidationError;
    public const string CODE_UNEXPECTED_ERROR = CommonErrorCodes.UnexpectedError;
    public const string CODE_NOT_FOUND = CommonErrorCodes.NotFound;
    public const string CODE_CONFLICT = CommonErrorCodes.Conflict;
    public const string CODE_UNAUTHORIZED = CommonErrorCodes.Unauthorized;
    public const string CODE_FORBIDDEN = CommonErrorCodes.Forbidden;
    public const string CODE_BAD_REQUEST = CommonErrorCodes.BadRequest;
    public const string CODE_TOO_MANY_REQUESTS = CommonErrorCodes.RateLimited;
    public const string CODE_SERVICE_UNAVAILABLE = CommonErrorCodes.ServiceUnavailable;
    public const string CODE_STORAGE_UNAVAILABLE = "STORAGE_UNAVAILABLE";

    // Authentication Errors
    public const string CODE_INVALID_CREDENTIALS = "AUTH_INVALID_CREDENTIALS";
    public const string CODE_EMAIL_ALREADY_IN_USE = "EMAIL_IN_USE";
    public const string CODE_EMAIL_NOT_VERIFIED = "AUTH_EMAIL_NOT_VERIFIED";
    public const string CODE_EMAIL_ALREADY_VERIFIED = "AUTH_EMAIL_ALREADY_VERIFIED";
    public const string CODE_ACCOUNT_DEACTIVATED = "AUTH_ACCOUNT_DEACTIVATED";
    public const string CODE_ACCOUNT_LOCKED = "AUTH_ACCOUNT_LOCKED";
    public const string CODE_USER_NOT_FOUND = "USER_NOT_FOUND";
    public const string CODE_ROLE_NOT_FOUND = "AUTH_ROLE_NOT_FOUND";
    public const string CODE_PASSWORD_NOT_SET = "AUTH_PASSWORD_NOT_SET";
    public const string CODE_EMAIL_CHANGE_NOT_ALLOWED = "EMAIL_CHANGE_NOT_ALLOWED";

    // Verification Code Errors
    public const string CODE_VERIFICATION_CODE_INVALID_OR_EXPIRED = "AUTH_CODE_INVALID";
    public const string CODE_VERIFICATION_CODE_FAILED_TO_SEND = "AUTH_CODE_SEND_FAILED";
    public const string CODE_VERIFICATION_CODE_TOO_MANY_ATTEMPTS = "AUTH_CODE_TOO_MANY_ATTEMPTS";
    public const string CODE_VERIFICATION_CODE_TOO_MANY_SENDS = "AUTH_CODE_TOO_MANY_SENDS";
    public const string CODE_VERIFICATION_CODE_RESEND_TOO_SOON = "AUTH_CODE_RESEND_TOO_SOON";

    // Refresh Token & External Sign-In
    public const string CODE_REFRESH_TOKEN_INVALID = "AUTH_REFRESH_TOKEN_INVALID";
    public const string CODE_GOOGLE_TOKEN_INVALID = "AUTH_GOOGLE_TOKEN_INVALID";
    public const string CODE_GOOGLE_NOT_CONFIGURED = "AUTH_GOOGLE_NOT_CONFIGURED";
    public const string CODE_GOOGLE_EMAIL_NOT_VERIFIED = "AUTH_GOOGLE_EMAIL_NOT_VERIFIED";
    public const string CODE_VNEID_TOKEN_INVALID = "AUTH_VNEID_TOKEN_INVALID";
    public const string CODE_VNEID_NOT_CONFIGURED = "AUTH_VNEID_NOT_CONFIGURED";
    public const string CODE_VNEID_TICKET_EXPIRED = "AUTH_VNEID_TICKET_EXPIRED";
    public const string CODE_VNEID_ALREADY_LINKED = "AUTH_VNEID_ALREADY_LINKED";

    // Safeguards & Handover
    public const string CODE_SELF_ACTION_FORBIDDEN = "SELF_ACTION_FORBIDDEN";
    public const string CODE_HANDOVER_REQUIRED = "HANDOVER_REQUIRED";

    // Session Errors
    public const string CODE_SESSION_TERMINATED = "SESSION_TERMINATED";
    public const string CODE_SESSION_EXPIRED_OR_INVALID = "SESSION_EXPIRED_OR_INVALID";


    // ==========================================
    // 2. IMPORT THÔNG ĐIỆP THÀNH CÔNG (SUCCESS MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_REGISTRATION_SUCCESS = AuthMessages.RegistrationSuccess;
    public const string MSG_VERIFICATION_SUCCESS = AuthMessages.VerificationSuccess;
    public const string MSG_RESEND_CODE_SUCCESS = AuthMessages.ResendCodeSuccess;
    public const string MSG_LOGIN_SUCCESS = AuthMessages.LoginSuccess;
    public const string MSG_TOKEN_REFRESH_SUCCESS = AuthMessages.TokenRefreshSuccess;
    public const string MSG_PASSWORD_RESET_CODE_SENT = AuthMessages.PasswordResetCodeSent;
    public const string MSG_PASSWORD_RESET_CODE_VALID = AuthMessages.PasswordResetCodeValid;
    public const string MSG_PASSWORD_RESET_SUCCESS = AuthMessages.PasswordResetSuccess;
    public const string MSG_PASSWORD_CHANGE_SUCCESS = AuthMessages.PasswordChangeSuccess;
    public const string MSG_LOGOUT_SUCCESS = AuthMessages.LogoutSuccess;

    public const string MSG_PROFILE_RETRIEVED_SUCCESS = UserMessages.ProfileRetrievedSuccess;
    public const string MSG_PROFILE_UPDATED_SUCCESS = UserMessages.ProfileUpdatedSuccess;
    public const string MSG_STAFF_LIST_RETRIEVED_SUCCESS = UserMessages.StaffListRetrievedSuccess;
    public const string MSG_STAFF_PROFILE_UPDATED_SUCCESS = UserMessages.StaffProfileUpdatedSuccess;

    public const string MSG_USER_LIST_RETRIEVED_SUCCESS = AdminUserMessages.UserListRetrievedSuccess;
    public const string MSG_MANAGER_LIST_RETRIEVED_SUCCESS = AdminUserMessages.ManagerListRetrievedSuccess;
    public const string MSG_USER_STATS_RETRIEVED_SUCCESS = AdminUserMessages.UserStatsRetrievedSuccess;
    public const string MSG_USER_DETAILS_RETRIEVED_SUCCESS = AdminUserMessages.UserDetailsRetrievedSuccess;
    public const string MSG_USER_CREATED_SUCCESS = AdminUserMessages.UserCreatedSuccess;
    public const string MSG_USER_ROLE_UPDATED_SUCCESS = AdminUserMessages.UserRoleUpdatedSuccess;
    public const string MSG_USER_ACTIVATED_SUCCESS = AdminUserMessages.UserActivatedSuccess;
    public const string MSG_USER_DEACTIVATED_SUCCESS = AdminUserMessages.UserDeactivatedSuccess;
    public const string MSG_USER_DELETED_SUCCESS = AdminUserMessages.UserDeletedSuccess;


    // ==========================================
    // 3. IMPORT THÔNG ĐIỆP LỖI / NGOẠI LỆ (ERROR & EXCEPTION MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VALIDATION_FAILED = CommonMessages.ValidationFailed;
    public const string MSG_DATABASE_OPERATION_FAILED = CommonMessages.DatabaseOperationFailed;
    public const string MSG_UNEXPECTED_ERROR = CommonMessages.UnexpectedError;

    public const string MSG_INVALID_CREDENTIALS = AuthMessages.InvalidCredentials;
    public const string MSG_ACCOUNT_DEACTIVATED = AuthMessages.AccountDeactivated;
    public const string MSG_ACCOUNT_LOCKED = AuthMessages.AccountLocked;
    public const string MSG_USER_NOT_FOUND = AuthMessages.UserNotFound;
    public const string MSG_DEFAULT_ROLE_NOT_FOUND = AuthMessages.DefaultRoleNotFound;
    public const string MSG_ROLE_NOT_FOUND = AuthMessages.RoleNotFound;
    public const string MSG_PASSWORD_NOT_SET = AuthMessages.PasswordNotSet;
    public const string MSG_EMAIL_ALREADY_IN_USE = AuthMessages.EmailAlreadyInUse;
    public const string MSG_EMAIL_NOT_VERIFIED = AuthMessages.EmailNotVerified;
    public const string MSG_EMAIL_ALREADY_VERIFIED = AuthMessages.EmailAlreadyVerified;
    public const string MSG_REFRESH_TOKEN_INVALID = AuthMessages.RefreshTokenInvalid;
    public const string MSG_GOOGLE_TOKEN_INVALID = AuthMessages.GoogleTokenInvalid;
    public const string MSG_GOOGLE_LOGIN_NOT_CONFIGURED = AuthMessages.GoogleLoginNotConfigured;
    public const string MSG_SESSION_TERMINATED = AuthMessages.SessionTerminated;
    public const string MSG_UNAUTHORIZED_ACCESS = AuthMessages.UnauthorizedAccess;
    public const string MSG_FORBIDDEN_ACCESS = AuthMessages.ForbiddenAccess;
    public const string MSG_VNEID_TOKEN_INVALID = AuthMessages.VneidTokenInvalid;
    public const string MSG_VNEID_LOGIN_NOT_CONFIGURED = AuthMessages.VneidLoginNotConfigured;
    public const string MSG_VNEID_TICKET_EXPIRED = AuthMessages.VneidTicketExpired;
    public const string MSG_VNEID_ALREADY_LINKED = AuthMessages.VneidAlreadyLinked;

    public const string MSG_SELF_DELETION_FORBIDDEN = AdminUserMessages.SelfDeletionForbidden;
    public const string MSG_SELF_DEACTIVATION_FORBIDDEN = AdminUserMessages.SelfDeactivationForbidden;
    public const string MSG_SELF_DEMOTION_FORBIDDEN = AdminUserMessages.SelfDemotionForbidden;
    public const string MSG_HANDOVER_REQUIRED = AdminUserMessages.HandoverRequired;


    // ==========================================
    // 4. BACKWARD COMPATIBILITY ALIASES
    // ==========================================
    public const string ValidationFailed = CODE_VALIDATION_FAILED;
    public const string UnexpectedError = CODE_UNEXPECTED_ERROR;
    public const string NotFound = CODE_NOT_FOUND;
    public const string Conflict = CODE_CONFLICT;
    public const string Unauthorized = CODE_UNAUTHORIZED;
    public const string Forbidden = CODE_FORBIDDEN;
    public const string BadRequest = CODE_BAD_REQUEST;
    public const string TooManyRequests = CODE_TOO_MANY_REQUESTS;
    public const string ServiceUnavailable = CODE_SERVICE_UNAVAILABLE;
    public const string StorageUnavailable = CODE_STORAGE_UNAVAILABLE;

    public const string InvalidCredentials = CODE_INVALID_CREDENTIALS;
    public const string EmailAlreadyInUse = CODE_EMAIL_ALREADY_IN_USE;
    public const string EmailNotVerified = CODE_EMAIL_NOT_VERIFIED;
    public const string EmailAlreadyVerified = CODE_EMAIL_ALREADY_VERIFIED;
    public const string AccountDeactivated = CODE_ACCOUNT_DEACTIVATED;
    public const string AccountLocked = CODE_ACCOUNT_LOCKED;
    public const string UserNotFound = CODE_USER_NOT_FOUND;
    public const string RoleNotFound = CODE_ROLE_NOT_FOUND;
    public const string PasswordNotSet = CODE_PASSWORD_NOT_SET;
    public const string EmailChangeNotAllowed = CODE_EMAIL_CHANGE_NOT_ALLOWED;

    public const string VerificationCodeInvalidOrExpired = CODE_VERIFICATION_CODE_INVALID_OR_EXPIRED;
    public const string VerificationCodeFailedToSend = CODE_VERIFICATION_CODE_FAILED_TO_SEND;
    public const string VerificationCodeTooManyAttempts = CODE_VERIFICATION_CODE_TOO_MANY_ATTEMPTS;
    public const string VerificationCodeTooManySends = CODE_VERIFICATION_CODE_TOO_MANY_SENDS;
    public const string VerificationCodeResendTooSoon = CODE_VERIFICATION_CODE_RESEND_TOO_SOON;

    public const string RefreshTokenInvalid = CODE_REFRESH_TOKEN_INVALID;
    public const string GoogleTokenInvalid = CODE_GOOGLE_TOKEN_INVALID;
    public const string GoogleNotConfigured = CODE_GOOGLE_NOT_CONFIGURED;
    public const string GoogleEmailNotVerified = CODE_GOOGLE_EMAIL_NOT_VERIFIED;
    public const string VneidTokenInvalid = CODE_VNEID_TOKEN_INVALID;
    public const string VneidNotConfigured = CODE_VNEID_NOT_CONFIGURED;
    public const string VneidTicketExpired = CODE_VNEID_TICKET_EXPIRED;
    public const string VneidAlreadyLinked = CODE_VNEID_ALREADY_LINKED;

    public const string SelfActionForbidden = CODE_SELF_ACTION_FORBIDDEN;
    public const string HandoverRequired = CODE_HANDOVER_REQUIRED;

    public const string SessionTerminated = CODE_SESSION_TERMINATED;
    public const string SessionExpiredOrInvalid = CODE_SESSION_EXPIRED_OR_INVALID;
}
