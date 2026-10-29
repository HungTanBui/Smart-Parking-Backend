using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

/// <summary>
/// Command updating a user's profile details including name, phone, avatar, and optional email modification.
/// </summary>
/// <param name="UserId">Unique identifier of the target user account.</param>
/// <param name="FullName">Updated full name.</param>
/// <param name="PhoneNumber">Updated phone number.</param>
/// <param name="AvatarData">Optional raw byte content of uploaded avatar image.</param>
/// <param name="RemoveAvatar">Flag indicating whether existing avatar should be removed.</param>
/// <param name="AvatarUrl">Optional external HTTPS avatar image URL.</param>
/// <param name="Email">Optional modified email address (requires role privileges).</param>
/// <param name="RequiredRole">Optional required role constraint (e.g. Manager managing Staff).</param>
public record UpdateProfileCommand(
    Guid UserId,
    string? FullName,
    string? PhoneNumber,
    byte[]? AvatarData = null,
    bool RemoveAvatar = false,
    string? AvatarUrl = null,
    string? Email = null,
    string? RequiredRole = null
) : IRequest<UserProfileResult>, ITransactionalCommand;
