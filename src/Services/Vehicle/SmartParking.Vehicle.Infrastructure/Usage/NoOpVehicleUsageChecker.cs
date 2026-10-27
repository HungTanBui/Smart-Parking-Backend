using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Usage;

/// <summary>
/// TEMPORARY: Booking, Parking session and Subscription (monthly pass) services do not
/// expose vehicle usage yet, so no vehicle is considered in use. Replace with a real
/// implementation (e.g. gRPC calls to those services) when they exist; the delete handler
/// already calls <see cref="IVehicleUsageChecker"/>.
/// </summary>
public class NoOpVehicleUsageChecker : IVehicleUsageChecker
{
    public Task<bool> IsInUseAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
