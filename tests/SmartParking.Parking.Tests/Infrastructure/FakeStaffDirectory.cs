using System.Collections.Concurrent;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Stands in for Identity gRPC in API tests: tests register the people they create, and can switch the
/// directory "down" to check how the staff pages behave without Identity.
/// </summary>
public class FakeStaffDirectory : IStaffDirectory
{
    private readonly ConcurrentDictionary<Guid, StaffBasicInfo> _people = new();
    private readonly ConcurrentDictionary<Guid, bool> _unreachableFor = new();

    /// <summary>When true, <see cref="ListActiveStaffAsync"/> behaves as if Identity were down.</summary>
    public bool ListUnavailable { get; set; }

    public void Add(Guid userId, string fullName, string? phoneNumber = null, bool isActive = true, string role = "Staff") =>
        _people[userId] = new StaffBasicInfo(userId, fullName, phoneNumber, isActive, role);

    /// <summary>Lookups that include this id behave as if Identity were down.</summary>
    public void MakeUnreachableFor(Guid userId) => _unreachableFor[userId] = true;

    public Task<StaffDirectoryResult> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Any(_unreachableFor.ContainsKey))
        {
            return Task.FromResult(new StaffDirectoryResult(new Dictionary<Guid, StaffBasicInfo>(), Available: false));
        }

        var found = userIds.Where(_people.ContainsKey).ToDictionary(id => id, id => _people[id]);
        return Task.FromResult(new StaffDirectoryResult(found, Available: true));
    }

    public Task<StaffBasicInfo?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (_unreachableFor.ContainsKey(userId))
        {
            throw new ServiceUnavailableException(ManagerStaffMessages.IdentityUnavailable);
        }

        return Task.FromResult(_people.TryGetValue(userId, out var info) ? info : null);
    }

    public Task<IReadOnlyList<StaffBasicInfo>> ListActiveStaffAsync(CancellationToken cancellationToken)
    {
        if (ListUnavailable)
        {
            throw new ServiceUnavailableException(ManagerStaffMessages.IdentityUnavailable);
        }

        IReadOnlyList<StaffBasicInfo> staff = _people.Values
            .Where(p => p.IsActive && p.Role == "Staff")
            .OrderBy(p => p.FullName)
            .ToList();
        return Task.FromResult(staff);
    }
}
