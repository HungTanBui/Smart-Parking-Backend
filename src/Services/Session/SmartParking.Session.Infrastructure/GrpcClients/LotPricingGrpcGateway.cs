using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Infrastructure.GrpcClients;

/// <summary>
/// Calls Parking's GetLotPricing rpc and maps the tariff the same way check-in does.
/// </summary>
public class LotPricingGrpcGateway : ILotPricingGateway
{
    /// <summary>A quote is interactive: give up quickly instead of holding the caller while Parking hangs.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    private readonly ParkingLotGrpc.ParkingLotGrpcClient _client;
    private readonly ILogger<LotPricingGrpcGateway> _logger;

    public LotPricingGrpcGateway(ParkingLotGrpc.ParkingLotGrpcClient client, ILogger<LotPricingGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Fetches the tariff in force for an active lot from Parking, with its weekly peak schedule.
    /// </summary>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The lot's tariff, or <c>Found = false</c> when the lot does not exist or is not active.</returns>
    /// <exception cref="ServiceUnavailableException">Parking cannot be reached.</exception>
    public async Task<LotPricingResult> GetLotPricingAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        GetLotPricingResponse response;
        try
        {
            response = await _client.GetLotPricingAsync(
                new GetLotPricingRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Unlike check-in, a quote must not fall back to the default tariff: it would show a price the lot never set
            _logger.LogError(ex, "ParkingLotGrpc.GetLotPricing failed for Lot={LotId}.", parkingLotId);
            throw new ServiceUnavailableException(FeeEstimateMessages.ParkingUnavailable, ex);
        }

        if (!response.Found)
        {
            return new LotPricingResult(false, false, parkingLotId, SessionPricingSnapshot.Default, 1.0m);
        }

        var pricing = SessionPricingSnapshotMapper.FromTariff(
            response.GraceMinutes, response.RoundingMinutes, response.FirstBlockMinutes, response.FirstBlockPriceVnd,
            response.HourlyPriceVnd, response.OvernightFeeVnd, response.ExtendedBlockMinutes, response.ExtendedBlockPriceVnd,
            response.OvernightStart, response.OvernightEnd);

        return new LotPricingResult(
            Found: true,
            HasTariff: response.HasTariff,
            ParkingLotId: Guid.TryParse(response.ParkingLotId, out var lotGuid) ? lotGuid : parkingLotId,
            Pricing: pricing,
            MaxDynamicMultiplier: response.MaxDynamicMultiplier >= 1.0
                ? Math.Round((decimal)response.MaxDynamicMultiplier, 2)
                : 1.0m,
            PeakWindows: PeakWindowSpec.ParseAll(
                response.PeakWindows.Select(m => (m.Start, m.End, (IEnumerable<int>)m.IsoDays, m.Multiplier)),
                reason => _logger.LogWarning("Skipped a peak window of Lot={LotId}: {Reason}.", parkingLotId, reason)));
    }
}
