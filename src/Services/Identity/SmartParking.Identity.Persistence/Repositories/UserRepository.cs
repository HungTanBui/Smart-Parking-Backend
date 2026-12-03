using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Identity.Domain.Models;

namespace SmartParking.Identity.Persistence.Repositories;

public class UserRepository : IUserRepository
{
    private readonly IdentityDbContext _context;

    public UserRepository(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);
    }

    /// <summary>
    /// Finds the active (non-deleted) user linked to a Google identity.
    /// </summary>
    /// <param name="googleSubject">Google OAuth subject identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user with its role, or null when none is linked or the owner was soft-deleted.</returns>
    public async Task<User?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => !u.IsDeleted && u.GoogleSubject == googleSubject, cancellationToken);
    }

    /// <summary>
    /// Finds the active (non-deleted) user linked to a VNeID identity.
    /// </summary>
    /// <param name="vneidSubject">Pseudonymous VNeID subject identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user with its role, or null when none is linked or the owner was soft-deleted.</returns>
    public async Task<User?> GetByVneidSubjectAsync(string vneidSubject, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => !u.IsDeleted && u.VneidSubject == vneidSubject, cancellationToken);
    }

    /// <summary>
    /// Finds a user by phone number.
    /// </summary>
    /// <param name="phoneNumber">Phone number to look up.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user with its role, or null when none matches.</returns>
    public async Task<User?> GetByPhoneNumberAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.PhoneNumber == phoneNumber, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Loads all non-deleted users assigned the Staff role, filtered in SQL.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Users with the Staff role.</returns>
    public async Task<IReadOnlyList<User>> GetStaffUsersAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .AsNoTracking()
            .Where(u => u.RoleId == Roles.StaffId || u.Role.RoleName == Roles.Staff)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Email)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<User>> GetByRoleNameAsync(string roleName, bool? isActiveOnly = null, CancellationToken cancellationToken = default)
    {
        var normalizedRole = roleName.Trim().ToLower();
        var query = _context.Users
            .Include(u => u.Role)
            .AsNoTracking()
            .Where(u => u.Role.RoleName.ToLower() == normalizedRole);

        if (isActiveOnly.HasValue)
        {
            query = query.Where(u => u.Status == isActiveOnly.Value);
        }

        return await query
            .OrderBy(u => u.FullName)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<User> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Users
            .Include(u => u.Role)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(u =>
                u.FullName.Contains(s) ||
                u.Email.Contains(s) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(s)));
        }

        if (!string.IsNullOrWhiteSpace(role) && !role.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var r = role.Trim();
            query = query.Where(u => u.Role.RoleName.ToLower() == r.ToLower());
        }

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (status.Equals("active", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => u.Status);
            }
            else if (status.Equals("inactive", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => !u.Status);
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var safePage = page < 1 ? 1 : page;
        var safePageSize = Math.Clamp(pageSize < 1 ? 7 : pageSize, 1, 50);

        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<UserStatsResult> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        var total = await _context.Users.CountAsync(cancellationToken);
        var active = await _context.Users.CountAsync(u => u.Status, cancellationToken);
        var inactive = total - active;
        var admin = await _context.Users.CountAsync(u => u.Role.RoleName == Roles.Admin, cancellationToken);
        var manager = await _context.Users.CountAsync(u => u.Role.RoleName == Roles.Manager, cancellationToken);
        var staff = await _context.Users.CountAsync(u => u.Role.RoleName == Roles.Staff, cancellationToken);
        var customer = await _context.Users.CountAsync(u => u.Role.RoleName == Roles.User, cancellationToken);

        return new UserStatsResult(total, active, inactive, admin, manager, staff, customer);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        await _context.Users.AddAsync(user, cancellationToken);
    }

    public void Update(User user)
    {
        _context.Users.Update(user);
    }

    public void Delete(User user)
    {
        _context.Users.Remove(user);
    }

    public async Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return await _context.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);
    }

    public async Task<int> DeleteUnverifiedExpiredUsersAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Where(u => !u.IsEmailVerified && u.VneidSubject == null && u.CreatedAt < cutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
