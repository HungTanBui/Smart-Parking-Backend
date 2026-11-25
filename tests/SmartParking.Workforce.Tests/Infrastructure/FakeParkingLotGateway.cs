using System.Collections.Concurrent;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// In-memory stand-in for the Parking service: lots, their managers and the staff on duty.
/// </summary>
public sealed class FakeParkingLotGateway : IParkingLotGateway
{
    private readonly ConcurrentDictionary<Guid, LotInfo> _lots = new();
    private readonly ConcurrentDictionary<Guid, LotStaffAssignment> _staffOnDuty = new();

    /// <summary>When true every call fails like an unreachable Parking service.</summary>
    public bool Unavailable { get; set; }

    /// <summary>
    /// Adds (or replaces) a lot.
    /// </summary>
    /// <param name="managerId">The manager who owns the lot; null for none.</param>
    /// <param name="code">The lot code; a unique one when null.</param>
    /// <param name="latitude">Lot latitude.</param>
    /// <param name="longitude">Lot longitude.</param>
    /// <returns>The lot.</returns>
    public LotInfo AddLot(Guid? managerId, string? code = null, decimal latitude = 10.772123m, decimal longitude = 106.698765m)
    {
        var id = Guid.NewGuid();
        var lot = new LotInfo(id, code ?? $"lot-{id:N}"[..14], $"Bãi thử {id:N}"[..16], true, managerId, latitude, longitude,
            latitude + 0.000077m, longitude + 0.000035m);
        _lots[id] = lot;
        return lot;
    }

    /// <summary>
    /// Puts a staff member on duty at a lot (replacing their current lot, one lot per person).
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    public void PutStaff(Guid staffUserId, Guid lotId) =>
        _staffOnDuty[staffUserId] = new LotStaffAssignment(Guid.NewGuid(), staffUserId, lotId, DateTimeOffset.UtcNow.AddDays(-30));

    /// <summary>
    /// Takes a staff member off duty.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    public void RemoveStaff(Guid staffUserId) => _staffOnDuty.TryRemove(staffUserId, out _);

    /// <summary>
    /// Gets a lot by id.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lot, or null.</returns>
    public Task<LotInfo?> GetSummaryAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        ThrowIfUnavailable();
        return Task.FromResult(_lots.TryGetValue(lotId, out var lot) ? lot : null);
    }

    /// <summary>
    /// Lists the staff on duty at a lot.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignments of the lot.</returns>
    public Task<IReadOnlyList<LotStaffAssignment>> GetActiveAssignmentsByLotIdAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        ThrowIfUnavailable();
        IReadOnlyList<LotStaffAssignment> list = _staffOnDuty.Values.Where(a => a.ParkingLotId == lotId).ToList();
        return Task.FromResult(list);
    }

    /// <summary>
    /// Gets the lot a staff member works at.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignment, or null.</returns>
    public Task<LotStaffAssignment?> GetActiveByStaffIdAsync(Guid staffUserId, CancellationToken cancellationToken = default)
    {
        ThrowIfUnavailable();
        return Task.FromResult(_staffOnDuty.TryGetValue(staffUserId, out var a) ? a : null);
    }

    /// <summary>
    /// Fails like an unreachable Parking service when <see cref="Unavailable"/> is set.
    /// </summary>
    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new ServiceUnavailableException("Parking unavailable (test).");
        }
    }
}
