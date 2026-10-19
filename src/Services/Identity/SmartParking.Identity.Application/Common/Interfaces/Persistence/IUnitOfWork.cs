using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Common.Interfaces.Persistence;

/// <summary>
/// Unit of Work interface coordinating transactions and repositories.
/// </summary>
public interface IUnitOfWork
{
    IUserRepository UserRepository { get; }
    IRoleRepository RoleRepository { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
