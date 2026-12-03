using System.Collections.Concurrent;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Stand-in for the Workforce service: records every "release staff from lot" call and can fail like an
/// unreachable service.
/// </summary>
public sealed class RecordingWorkforceGateway : IWorkforceGateway
{
    /// <summary>The (staff, lot) pairs the Parking service asked Workforce to release, in call order.</summary>
    public ConcurrentQueue<(Guid StaffUserId, Guid LotId)> Releases { get; } = new();

    /// <summary>When true every call throws, like a Workforce service that is down.</summary>
    public bool Unavailable { get; set; }

    /// <summary>
    /// Records the call, or throws when <see cref="Unavailable"/> is set.
    /// </summary>
    /// <param name="staffUserId">The staff member taken off the lot.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Always 0 (no real shifts in the Parking tests).</returns>
    /// <exception cref="InvalidOperationException">When <see cref="Unavailable"/> is set.</exception>
    public Task<int> ReleaseStaffFromLotAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new InvalidOperationException("Workforce unavailable (test).");
        }

        Releases.Enqueue((staffUserId, lotId));
        return Task.FromResult(0);
    }

    /// <summary>Shift answer returned by <see cref="IsStaffOnShiftAsync"/>; defaults to on shift.</summary>
    public bool OnShift { get; set; } = true;

    /// <summary>Returns <see cref="OnShift"/>.</summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The configured shift answer.</returns>
    public Task<bool> IsStaffOnShiftAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken) => Task.FromResult(OnShift);
}
