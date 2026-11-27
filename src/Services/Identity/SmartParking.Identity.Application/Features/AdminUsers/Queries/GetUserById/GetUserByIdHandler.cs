using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;

/// <summary>
/// Handler retrieving detailed account information for a user by ID or email.
/// </summary>
public class GetUserByIdHandler : IRequestHandler<GetUserByIdQuery, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetUserByIdHandler"/> class.
    /// </summary>
    /// <param name="userRepository">Repository for user data lookup.</param>
    public GetUserByIdHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Finds a user account by GUID or email and maps it to a managed user DTO.
    /// </summary>
    /// <param name="request">Query containing the target user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The managed user DTO.</returns>
    public async Task<ManagedUserDto> Handle(GetUserByIdQuery request, CancellationToken cancellationToken)
    {
        User? user = null;
        if (Guid.TryParse(request.UserId, out var guid))
        {
            user = await _userRepository.GetByIdAsync(guid, cancellationToken);
        }

        if (user == null)
        {
            user = await _userRepository.GetByEmailAsync(request.UserId, cancellationToken);
        }

        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_USER_NOT_FOUND);
        }

        return new ManagedUserDto(
            user.UserId.ToString(),
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.Role?.RoleName?.ToLowerInvariant() ?? "user",
            user.Status,
            user.AvatarUrl,
            user.CreatedAt
        );
    }
}
