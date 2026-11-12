using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetSlotById;

public sealed record GetSlotByIdQuery(Guid SlotId) : IRequest<ParkingSlotDto?>;

public sealed class GetSlotByIdHandler : IRequestHandler<GetSlotByIdQuery, ParkingSlotDto?>
{
    private readonly IParkingSlotRepository _slotRepository;

    public GetSlotByIdHandler(IParkingSlotRepository slotRepository)
    {
        _slotRepository = slotRepository;
    }

    public async Task<ParkingSlotDto?> Handle(GetSlotByIdQuery request, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.GetByIdAsync(request.SlotId, cancellationToken);
        return slot == null ? null : ParkingSlotDto.From(slot);
    }
}

