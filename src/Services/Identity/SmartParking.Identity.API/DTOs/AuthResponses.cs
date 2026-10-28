namespace SmartParking.Identity.API.DTOs;

public record UserResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? AvatarUrl = null
);

public record RegisterResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    bool IsEmailVerified
);

/// <summary>Either a session (Login) or, for a new user VNeID gave no email for, a ticket to set up and verify an email.</summary>
public record VneidLoginResponse(
    bool RequiresEmail,
    string? Ticket,
    LoginResponse? Login,
    bool EmailCodeSent = false,
    DateTimeOffset? TicketExpiresAt = null
);

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn,
    UserResponse User
);
