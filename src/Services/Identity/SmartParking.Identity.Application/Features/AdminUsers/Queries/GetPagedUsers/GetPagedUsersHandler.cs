using MediatR;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;

/// <summary>
/// Handler querying paginated user accounts with role resolution and safe boundary clamps.
/// </summary>
public class GetPagedUsersHandler : IRequestHandler<GetPagedUsersQuery, PagedUsersResultDto>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetPagedUsersHandler"/> class with the user repository.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence and paged queries.</param>
    public GetPagedUsersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Handles retrieving a paginated list of user accounts based on filter and search parameters.
    /// </summary>
    /// <param name="request">The get paged users query containing page number, page size, search terms, and filters.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A paged result DTO containing user accounts and pagination metadata.</returns>
    public async Task<PagedUsersResultDto> Handle(GetPagedUsersQuery request, CancellationToken cancellationToken)
    {
        var safePage = request.Page < 1 ? 1 : request.Page;
        var safePageSize = request.PageSize < 1 ? 6 : Math.Min(request.PageSize, 50);

        var (items, totalCount) = await _userRepository.GetPagedAsync(
            safePage,
            safePageSize,
            request.Search,
            request.Role,
            request.Status,
            cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling((double)totalCount / safePageSize);

        var dtos = (items ?? []).Select(u => new ManagedUserDto(
            u.UserId.ToString(),
            u.Email,
            u.FullName,
            u.PhoneNumber,
            u.Role?.RoleName?.ToLowerInvariant() ?? "user",
            u.Status,
            u.AvatarUrl,
            u.CreatedAt
        )).ToList();

        return new PagedUsersResultDto(
            dtos,
            safePage,
            safePageSize,
            totalCount,
            totalPages
        );
    }
}
