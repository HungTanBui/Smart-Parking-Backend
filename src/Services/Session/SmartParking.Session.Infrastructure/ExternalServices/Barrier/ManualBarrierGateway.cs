using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Infrastructure.ExternalServices.Barrier;

/// <summary>
/// Configuration options selecting how the entry barrier gateway operates.
/// </summary>
public sealed class BarrierOptions
{
    /// <summary>
    /// Configuration section name for barrier gateway settings.
    /// </summary>
    public const string SectionName = "Barrier";

    /// <summary>
    /// Barrier operating mode: <c>Manual</c> (default when no physical hardware is connected) or <c>Simulated</c>.
    /// </summary>
    public string Mode { get; set; } = "Manual";
}

/// <summary>
/// Default barrier gateway used when no physical barrier hardware is connected.
/// Keeps the barrier closed (<c>Opened = false</c>) and instructs the operator to confirm manually.
/// </summary>
public sealed class ManualBarrierGateway : IBarrierGateway
{
    private readonly ILogger<ManualBarrierGateway> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ManualBarrierGateway"/>.
    /// </summary>
    /// <param name="logger">Logger for manual barrier operation audit events.</param>
    public ManualBarrierGateway(ILogger<ManualBarrierGateway> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Records that automatic barrier opening was skipped because the lane runs in manual mode.
    /// </summary>
    /// <param name="command">The barrier open command details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A closed result instructing the operator to confirm manually.</returns>
    public Task<BarrierOpenResult> OpenEntryBarrierAsync(
        BarrierOpenCommand command,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[MANUAL BARRIER] Bỏ qua mở tự động cho bãi {ParkingLotId}, biển số {LicensePlate}, lý do {Reason} (chưa kết nối phần cứng barrier).",
            command.ParkingLotId,
            command.LicensePlate,
            command.Reason);

        return Task.FromResult(new BarrierOpenResult(false, "Vận hành thủ công – nhân viên xác nhận mở cổng"));
    }
}
