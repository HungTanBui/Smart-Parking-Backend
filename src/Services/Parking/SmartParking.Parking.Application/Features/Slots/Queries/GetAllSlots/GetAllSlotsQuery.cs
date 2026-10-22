using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;

/// <summary>
/// Slots of one lot (optionally one floor number). Without <paramref name="LotId"/> it is the default lot
/// (the seeded 3D lot), exactly as before multiple lots existed.
/// </summary>
public record GetAllSlotsQuery(int? FloorNumber = null, string? LotId = null) : IRequest<IEnumerable<ParkingSlotDto>>
{
    public GetAllSlotsQuery(int? floorNumber, Guid? lotId) : this(floorNumber, lotId?.ToString()) { }
}

/// <summary>
/// Xử lý truy vấn lấy danh sách tất cả các ô đỗ xe trong bãi hoặc lọc theo số tầng.
/// </summary>
public class GetAllSlotsHandler : IRequestHandler<GetAllSlotsQuery, IEnumerable<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IParkingLotRepository? _lotRepository;

    public GetAllSlotsHandler(IParkingSlotRepository slotRepository, IParkingLotRepository? lotRepository = null)
    {
        _slotRepository = slotRepository;
        _lotRepository = lotRepository;
    }

    /// <summary>
    /// Thực thi truy xuất danh sách ô đỗ từ cơ sở dữ liệu dựa theo điều kiện lọc tầng.
    /// </summary>
    public async Task<IEnumerable<ParkingSlotDto>> Handle(GetAllSlotsQuery request, CancellationToken cancellationToken)
    {
        IEnumerable<ParkingSlot> slots;
        if (!string.IsNullOrWhiteSpace(request.LotId))
        {
            var search = request.LotId.Trim();
            Guid? lotGuid = Guid.TryParse(search, out var parsedGuid) ? parsedGuid : null;
            if (lotGuid == null && _lotRepository != null)
            {
                var lotByCode = await _lotRepository.GetByCodeAsync(search, cancellationToken);
                if (lotByCode == null && (search.Equals("lot-central", StringComparison.OrdinalIgnoreCase) || search.Equals("central", StringComparison.OrdinalIgnoreCase)))
                {
                    lotByCode = await _lotRepository.GetByCodeAsync("bai-xe-nguyen-hue", cancellationToken);
                }
                lotGuid = lotByCode?.Id;
            }

            if (lotGuid.HasValue)
            {
                slots = await _slotRepository.GetSlotsOfLotAsync(lotGuid.Value, request.FloorNumber, cancellationToken);
            }
            else if (request.FloorNumber.HasValue)
            {
                slots = await _slotRepository.GetSlotsByFloorNumberAsync(request.FloorNumber.Value, cancellationToken);
            }
            else
            {
                slots = await _slotRepository.GetAllSlotsAsync(cancellationToken);
            }
        }
        else if (request.FloorNumber.HasValue)
        {
            slots = await _slotRepository.GetSlotsByFloorNumberAsync(request.FloorNumber.Value, cancellationToken);
        }
        else
        {
            slots = await _slotRepository.GetAllSlotsAsync(cancellationToken);
        }

        return slots.Select(s => new ParkingSlotDto(
            s.Id,
            s.SlotCode,
            s.FloorId,
            s.ZoneId,
            s.Zone?.ZoneCode ?? string.Empty,
            s.Zone?.ZoneName ?? string.Empty,
            s.SlotNumber,
            s.Status,
            s.SlotType,
            s.IsNearElevator,
            s.PositionX,
            s.PositionY,
            s.PositionZ,
            s.RotationY,
            s.CurrentPlateNumber,
            s.ReservedByUserId,
            s.ReservedUntil,
            s.LastStatusChangedAt
        ));
    }
}
