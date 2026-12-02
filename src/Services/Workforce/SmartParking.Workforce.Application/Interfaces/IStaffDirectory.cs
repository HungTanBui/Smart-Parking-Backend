namespace SmartParking.Workforce.Application.Interfaces;

/// <summary>
/// Minimal profile of a staff member, owned by the Identity service. <see cref="Role"/> is the account role
/// name (Admin, Manager, Staff, User) so callers can check that only Staff are assigned to a lot.
/// </summary>
public sealed record StaffBasicInfo(
    Guid UserId,
    string FullName,
    string? PhoneNumber,
    bool IsActive,
    string Role,
    DateTime? CreatedAt = null,
    string? AvatarUrl = null);

/// <summary>
/// Result of a directory lookup. <see cref="Available"/> is false when Identity could not be reached, so the
/// caller can still show the assignments and say that the names are missing instead of failing the page.
/// Unknown ids are simply absent from <see cref="Found"/>.
/// </summary>
public sealed record StaffDirectoryResult(IReadOnlyDictionary<Guid, StaffBasicInfo> Found, bool Available);

/// <summary>Looks up who staff members are (Parking only stores their user ids).</summary>
public interface IStaffDirectory
{
    /// <summary>Returns the profiles found for the given user ids.</summary>
    Task<StaffDirectoryResult> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Returns one user's profile, or null when no user has this id. Throws
    /// <see cref="Common.Exceptions.ServiceUnavailableException"/> when Identity cannot be reached, because a
    /// write (assigning someone) must not go ahead without knowing who the person is.
    /// </summary>
    Task<StaffBasicInfo?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Every Staff account that is not locked, sorted by name. Throws
    /// <see cref="Common.Exceptions.ServiceUnavailableException"/> when Identity cannot be reached.
    /// </summary>
    Task<IReadOnlyList<StaffBasicInfo>> ListActiveStaffAsync(CancellationToken cancellationToken);
}
