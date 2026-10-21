using MediatR;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

public class GetParkingLotsHandler : IRequestHandler<GetParkingLotsQuery, PagedResult<ParkingLotDto>>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    public GetParkingLotsHandler(IParkingLotRepository lotRepository, IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    public async Task<PagedResult<ParkingLotDto>> Handle(GetParkingLotsQuery request, CancellationToken cancellationToken)
    {
        ParkingLotStatus? status = ParkingLotFieldParser.TryParseStatus(request.Status, out var parsed) ? parsed : null;
        var search = TextNormalizer.CollapseSpaces(request.Search);

        var criteria = new ParkingLotSearchCriteria(
            Search: string.IsNullOrEmpty(search) ? null : search,
            Status: status,
            IncludeInactive: request.CallerIsAdmin && request.IncludeInactive,
            Page: request.Page,
            PageSize: request.PageSize);

        var (lots, total) = await _lotRepository.SearchAsync(criteria, cancellationToken);
        var counts = await _slotRepository.GetStatusCountsByLotsAsync(lots.Select(l => l.Id).ToList(), cancellationToken);

        var items = lots
            .Select(l => ParkingLotDto.From(l, counts.GetValueOrDefault(l.Id), request.CallerIsAdmin))
            .ToList();

        return new PagedResult<ParkingLotDto>(items, request.Page, request.PageSize, total);
    }
}
