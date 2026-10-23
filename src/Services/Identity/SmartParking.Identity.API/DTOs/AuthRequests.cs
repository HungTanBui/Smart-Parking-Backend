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

/// <summary>
/// First call: the VNeID callback's code with the PKCE verifier, redirect URI and nonce.
/// Second call (new user without email): the ticket from the first response plus the typed email.
/// </summary>
public record VneidLoginRequest(
    string? Code,
    string? CodeVerifier,
    string? RedirectUri,
    string? Nonce,
    string? Ticket,
    string? Email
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
