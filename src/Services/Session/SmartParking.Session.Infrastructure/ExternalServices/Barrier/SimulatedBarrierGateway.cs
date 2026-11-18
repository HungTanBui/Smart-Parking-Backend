using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Infrastructure.ExternalServices.Barrier;

/// <summary>
/// Simulated IoT entry barrier gateway used until physical IoT hardware is connected (US-5.2).
/// Logs the open command and returns a confirmation message for the staff screen.
/// </summary>
public sealed class SimulatedBarrierGateway : IBarrierGateway
{
    private readonly ILogger<SimulatedBarrierGateway> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedBarrierGateway"/> class.
    /// </summary>
    /// <param name="logger">Logger for simulated barrier audit events.</param>
    public SimulatedBarrierGateway(ILogger<SimulatedBarrierGateway> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task<BarrierOpenResult> OpenEntryBarrierAsync(
        BarrierOpenCommand command,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[SIMULATED IOT] Đã mở barrier cổng vào cho bãi {ParkingLotId}, biển số {LicensePlate}, lý do {Reason}, mã đặt chỗ {ReservationCode}.",
            command.ParkingLotId,
            command.LicensePlate,
            command.Reason,
            command.ReservationCode ?? "N/A");

        return Task.FromResult(new BarrierOpenResult(true, "Đã mở barrier"));
    }
}
