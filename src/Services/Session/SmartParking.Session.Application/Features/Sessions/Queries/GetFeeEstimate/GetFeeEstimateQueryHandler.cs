using MediatR;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;

/// <summary>
/// Estimates a fee with the same <see cref="SessionFeeCalculator"/> check-out uses, so a quote never differs from the
/// amount charged for the same times and tariff.
/// </summary>
public class GetFeeEstimateQueryHandler : IRequestHandler<GetFeeEstimateQuery, FeeEstimateDto>
{
    private readonly ILotPricingGateway _pricingGateway;

    public GetFeeEstimateQueryHandler(ILotPricingGateway pricingGateway)
    {
        _pricingGateway = pricingGateway;
    }

    /// <summary>
    /// Fetches the lot's tariff and peak schedule from Parking and computes the fee and its parts (peak hours by time
    /// segment, as check-out does).
    /// </summary>
    /// <param name="request">The lot and the planned entry and exit times.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The estimated fee, its breakdown and the tariff used.</returns>
    /// <exception cref="NotFoundException">The lot does not exist or is not active (404, LOT_NOT_FOUND).</exception>
    /// <exception cref="ServiceUnavailableException">Parking cannot be reached (500, SERVICE_UNAVAILABLE).</exception>
    public async Task<FeeEstimateDto> Handle(GetFeeEstimateQuery request, CancellationToken cancellationToken)
    {
        var lot = await _pricingGateway.GetLotPricingAsync(request.LotId, cancellationToken);
        if (!lot.Found)
        {
            throw new NotFoundException(FeeEstimateErrorCodes.LotNotFound, null, FeeEstimateMessages.LotNotFound);
        }

        // The nearly-full surcharge is only known when the car actually enters, so the estimate never adds it
        var pricing = lot.Pricing with { DynamicMultiplier = 1.0m, PeakWindows = lot.PeakWindows ?? [], OccupancyMultiplier = 1.0m };
        var detail = SessionFeeCalculator.CalculateDetailed(request.EntryTime, request.ExitTime, pricing);

        return FeeEstimateDto.From(lot.ParkingLotId, detail, pricing, lot.HasTariff, lot.MaxDynamicMultiplier);
    }
}
