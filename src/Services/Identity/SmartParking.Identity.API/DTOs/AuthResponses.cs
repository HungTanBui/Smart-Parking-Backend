using System.Text.Json.Serialization;

namespace SmartParking.Identity.API.DTOs;

public record UserResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? AvatarUrl = null
);

/// <summary>A new account is always an unverified "User", so role and verification state are not sent.</summary>
public record RegisterResponse(
    Guid UserId,
    string Email,
    string FullName
);

/// <summary>
/// Either a session (Login) or, for a new user VNeID gave no email for, a ticket to set up and verify an email.
/// Ticket fields are null, and so left out of the JSON, once the user is signed in.
/// </summary>
public record VneidLoginResponse(
    bool RequiresEmail,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Ticket,
    LoginResponse? Login,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? EmailCodeSent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? TicketExpiresAt = null
);

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn,
    UserResponse User
);
