using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Models;

namespace SmartParking.Identity.Domain.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<User?> GetByGoogleSubjectAsync(string googleSubject, CancellationToken cancellationToken = default);
    /// <summary>
    /// Finds the user linked to a VNeID identity.
    /// </summary>
    /// <param name="vneidSubject">Pseudonymous VNeID subject identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user with its role, or null when none is linked.</returns>
    Task<User?> GetByVneidSubjectAsync(string vneidSubject, CancellationToken cancellationToken = default);
    /// <summary>
    /// Finds a user by phone number.
    /// </summary>
    /// <param name="phoneNumber">Phone number to look up.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user with its role, or null when none matches.</returns>
    Task<User?> GetByPhoneNumberAsync(string phoneNumber, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Loads all non-deleted users assigned the Staff role, filtered in SQL.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Users with the Staff role.</returns>
    Task<IReadOnlyList<User>> GetStaffUsersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<User>> GetByRoleNameAsync(string roleName, bool? isActiveOnly = null, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<User> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        string? status,
        CancellationToken cancellationToken = default);
    Task<UserStatsResult> GetStatsAsync(CancellationToken cancellationToken = default);
    Task AddAsync(User user, CancellationToken cancellationToken = default);
    void Update(User user);
    void Delete(User user);
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<int> DeleteUnverifiedExpiredUsersAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
