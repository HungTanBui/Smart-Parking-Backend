namespace SmartParking.Identity.Application.Features.AdminUsers.DTOs;

/// <summary>
/// A manager as listed in the Admin "assign lot owner" picker: only what the picker shows and sends back.
/// Role is always "manager" here and creation time is not shown, so neither is sent.
/// </summary>
public record ManagerOptionDto(
    string UserId,
    string Email,
    string FullName,
    bool IsActive
)
{
    // Aliases kept for the transition period, matching ManagedUserDto.
    public string Id => UserId;
    public bool Status => IsActive;
}
