using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartParking.Identity.Application.Common.Interfaces.Persistence;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Persistence.Repositories;

/// <summary>
/// Implementation of Unit of Work managing database transactions and repository operations on IdentityDbContext.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly IdentityDbContext _context;
    private IDbContextTransaction? _currentTransaction;
    private IUserRepository? _userRepository;
    private IRoleRepository? _roleRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfWork"/> class with database context and repositories.
    /// </summary>
    /// <param name="context">The EF Core database context.</param>
    /// <param name="userRepository">Repository for user data.</param>
    /// <param name="roleRepository">Repository for role data.</param>
    public UnitOfWork(IdentityDbContext context, IUserRepository userRepository, IRoleRepository roleRepository)
    {
        _context = context;
        _userRepository = userRepository;
        _roleRepository = roleRepository;
    }

    /// <summary>
    /// Gets the user repository instance.
    /// </summary>
    public IUserRepository UserRepository => _userRepository ??= new UserRepository(_context);

    /// <summary>
    /// Gets the role repository instance.
    /// </summary>
    public IRoleRepository RoleRepository => _roleRepository ??= new RoleRepository(_context);

    /// <summary>
    /// Gets a value indicating whether an active database transaction is currently in progress.
    /// </summary>
    public bool HasActiveTransaction => _currentTransaction != null || _context.Database.CurrentTransaction != null;

    /// <summary>
    /// Saves all changes made in this context to the database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The number of state entries written to the database.</returns>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Begins a new isolated database transaction asynchronously if none is active.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the transaction begin operation.</returns>
    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (HasActiveTransaction)
        {
            return;
        }

        try
        {
            _currentTransaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // For testing environments (e.g. In-Memory database) that do not support relational transactions
            _currentTransaction = null;
        }
    }

    /// <summary>
    /// Commits all pending changes and completes the current active transaction.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the transaction commit operation.</returns>
    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction == null)
        {
            await _context.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            await _currentTransaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await RollbackTransactionAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (_currentTransaction != null)
            {
                await _currentTransaction.DisposeAsync();
                _currentTransaction = null;
            }
        }
    }

    /// <summary>
    /// Rolls back the current active transaction, reverting any uncommitted database changes.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the transaction rollback operation.</returns>
    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (_currentTransaction != null)
            {
                await _currentTransaction.RollbackAsync(cancellationToken);
            }
        }
        finally
        {
            if (_currentTransaction != null)
            {
                await _currentTransaction.DisposeAsync();
                _currentTransaction = null;
            }
        }
    }
}
