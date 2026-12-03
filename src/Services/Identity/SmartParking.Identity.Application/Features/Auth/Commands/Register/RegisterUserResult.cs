namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

public record RegisterUserResult(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    bool IsEmailVerified
);
