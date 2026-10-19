using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;

public class GetParkingLotByIdHandler : IRequestHandler<GetParkingLotByIdQuery, ParkingLotDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    public GetParkingLotByIdHandler(IParkingLotRepository lotRepository, IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    public async Task<ParkingLotDto> Handle(GetParkingLotByIdQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetSummaryAsync(request.LotId, cancellationToken);

        if (lot == null || (!lot.IsActive && !request.CallerIsAdmin))
        {
            throw ParkingLotErrors.NotFound();
        }

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        return ParkingLotDto.From(lot, counts.GetValueOrDefault(lot.Id), request.CallerIsAdmin);
    }
}
