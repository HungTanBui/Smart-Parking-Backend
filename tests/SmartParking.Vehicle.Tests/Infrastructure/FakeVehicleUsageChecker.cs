using System.Collections.Concurrent;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Tests.Infrastructure;

/// <summary>Lets a test mark a vehicle as "in use" (booking / parking session / monthly pass).</summary>
public class FakeVehicleUsageChecker : IVehicleUsageChecker
{
    private readonly ConcurrentDictionary<Guid, bool> _inUse = new();

    public void MarkInUse(Guid vehicleId) => _inUse[vehicleId] = true;

    public void Release(Guid vehicleId) => _inUse.TryRemove(vehicleId, out _);

    public Task<bool> IsInUseAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_inUse.ContainsKey(vehicleId));
}
