using System.Text.Json.Serialization;

namespace SmartParking.Identity.API.DTOs;

/// <summary>
/// Authenticated user summary returned in login responses.
/// </summary>
/// <param name="UserId">Unique identifier of the user.</param>
/// <param name="Email">Email address of the user.</param>
/// <param name="FullName">Display name of the user.</param>
/// <param name="Role">Assigned role name.</param>
public record UserResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role
);

/// <summary>A new account is always an unverified "User", so role and verification state are not sent.</summary>
/// <param name="UserId">Unique identifier of the newly registered user.</param>
public record RegisterResponse(
    Guid UserId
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

/// <summary>
/// Authentication token pair and authenticated user payload.
/// </summary>
/// <param name="AccessToken">Signed JWT access token.</param>
/// <param name="RefreshToken">Opaque refresh token.</param>
/// <param name="User">Authenticated user details.</param>
public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    UserResponse User
);
