using MediatR;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetManagers;

/// <summary>Accounts with the Manager role (lot owners), for the admin to assign parking lots to them.</summary>
public record GetManagersQuery : IRequest<IReadOnlyList<ManagerSummary>>;

/// <summary>A manager account as shown to admins. <see cref="IsActive"/> is false for a locked account.</summary>
public sealed record ManagerSummary(Guid UserId, string Email, string FullName, string? PhoneNumber, bool IsActive);

public class GetManagersHandler : IRequestHandler<GetManagersQuery, IReadOnlyList<ManagerSummary>>
{
    private readonly IUserRepository _userRepository;

    public GetManagersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<IReadOnlyList<ManagerSummary>> Handle(GetManagersQuery request, CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);

        return users
            .Where(u => u.RoleId == Roles.ManagerId)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Email)
            .Select(u => new ManagerSummary(u.UserId, u.Email, u.FullName, u.PhoneNumber, u.Status))
            .ToList();
    }
}
