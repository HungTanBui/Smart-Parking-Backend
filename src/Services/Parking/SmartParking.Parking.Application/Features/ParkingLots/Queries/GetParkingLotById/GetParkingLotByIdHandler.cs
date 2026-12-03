using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;

public class GetParkingLotByIdHandler : IRequestHandler<GetParkingLotByIdQuery, ParkingLotDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;

    public GetParkingLotByIdHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
    }

    public async Task<ParkingLotDto> Handle(GetParkingLotByIdQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetSummaryAsync(request.LotId, cancellationToken);

        if (lot == null || (!lot.IsActive && !request.CallerIsAdmin))
        {
            throw ParkingLotErrors.NotFound();
        }

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        var effectivePolicy = await _pricingRepository.GetEffectiveAsync(lot.Id, DateTime.UtcNow, cancellationToken);
        var evSlots = await _slotRepository.GetLotIdsWithEvSlotsAsync([lot.Id], cancellationToken);
        var isEv = lot.Amenities.HasFlag(SmartParking.Parking.Domain.Enums.LotAmenities.EvCharging) || evSlots.Contains(lot.Id);

        return ParkingLotDto.From(
            lot,
            counts.GetValueOrDefault(lot.Id),
            request.CallerIsAdmin,
            hourlyPrice: effectivePolicy?.HourlyPrice,
            hasEvCharging: isEv);
    }
}
