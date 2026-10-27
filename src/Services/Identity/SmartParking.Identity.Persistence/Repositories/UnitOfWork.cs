using SmartParking.Identity.Application.Common.Interfaces.Persistence;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Persistence.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly IdentityDbContext _context;
    private IUserRepository? _userRepository;
    private IRoleRepository? _roleRepository;

    public UnitOfWork(IdentityDbContext context, IUserRepository userRepository, IRoleRepository roleRepository)
    {
        _context = context;
        _userRepository = userRepository;
        _roleRepository = roleRepository;
    }

    public IUserRepository UserRepository => _userRepository ??= new UserRepository(_context);
    public IRoleRepository RoleRepository => _roleRepository ??= new RoleRepository(_context);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
