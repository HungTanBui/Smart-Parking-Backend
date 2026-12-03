namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// A manager as listed in the Admin "assign lot owner" picker: only what the picker shows and sends back.
/// Role is always "manager" here and creation time is not shown, so neither is sent.
/// </summary>
/// <param name="UserId">Unique identifier of the manager user.</param>
/// <param name="Email">Email address of the manager.</param>
/// <param name="FullName">Display name of the manager.</param>
/// <param name="IsActive">Whether the manager account is active.</param>
public record ManagerOptionDto(
    string UserId,
    string Email,
    string FullName,
    bool IsActive
);
