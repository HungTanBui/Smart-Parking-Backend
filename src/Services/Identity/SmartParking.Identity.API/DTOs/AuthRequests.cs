namespace SmartParking.Identity.API.DTOs;

public record RegisterRequest(
    string Email,
    string FullName,
    string Password,
    string ConfirmPassword
);

public record VerifyEmailRequest(
    string Email,
    string Code
);

public record ResendCodeRequest(
    string Email
);

public record LoginRequest(
    string Email,
    string Password
);

public record GoogleLoginRequest(
    string IdToken
);

public record RefreshTokenRequest(
    string RefreshToken
);

public record ForgotPasswordRequest(
    string Email
);

public record VerifyResetCodeRequest(
    string Email,
    string Code
);

public record ResetPasswordRequest(
    string Email,
    string Code,
    string NewPassword,
    string ConfirmPassword
);
