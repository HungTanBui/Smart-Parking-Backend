using FluentAssertions;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for default interface implementations on <see cref="IVehicleOwnershipClient"/>.
/// </summary>
public class VehicleOwnershipClientDefaultTests
{
    /// <summary>
    /// Verifies the default interface implementation of <see cref="IVehicleOwnershipClient.GetEngineTypeByPlateAsync"/> returns <c>null</c>.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task IVehicleOwnershipClient_DefaultGetEngineTypeByPlateAsync_ReturnsNull()
    {
        IVehicleOwnershipClient client = new MinimalVehicleOwnershipClient();
        (await client.GetEngineTypeByPlateAsync("51A-12345")).Should().BeNull();
    }

    /// <summary>
    /// Minimal client that relies on the interface default for engine-type lookup.
    /// </summary>
    private sealed class MinimalVehicleOwnershipClient : IVehicleOwnershipClient
    {
        /// <summary>
        /// Reports every plate as owned; only the default engine-type lookup is under test.
        /// </summary>
        /// <param name="userId">The booking customer identifier.</param>
        /// <param name="plateNumber">The vehicle license plate.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>Always <c>true</c>.</returns>
        public Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
