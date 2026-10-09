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

public record RefreshTokenRequest(
    string RefreshToken
);
