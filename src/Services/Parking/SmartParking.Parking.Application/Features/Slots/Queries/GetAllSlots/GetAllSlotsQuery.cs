using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;

/// <summary>
/// Slots of one lot (optionally one floor number). Without <paramref name="LotId"/> it is the default lot
/// (the seeded 3D lot), exactly as before multiple lots existed. A <paramref name="LotId"/> (id or code) that matches
/// no lot is 404, never another lot's slots. Plate numbers are only filled in for a <paramref name="Caller"/> who may
/// operate the slot's lot.
/// </summary>
public record GetAllSlotsQuery(int? FloorNumber = null, string? LotId = null, LotCaller? Caller = null) : IRequest<IEnumerable<ParkingSlotDto>>
{
    public GetAllSlotsQuery(int? floorNumber, Guid? lotId) : this(floorNumber, lotId?.ToString()) { }
}

/// <summary>
/// Xử lý truy vấn lấy danh sách tất cả các ô đỗ xe trong bãi hoặc lọc theo số tầng.
/// </summary>
public class GetAllSlotsHandler : IRequestHandler<GetAllSlotsQuery, IEnumerable<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IParkingLotRepository _lotRepository;
    private readonly LotAccess _lotAccess;

    /// <summary>Creates the handler.</summary>
    /// <param name="slotRepository">Slots.</param>
    /// <param name="lotRepository">Lots (resolves a lot code).</param>
    /// <param name="lotAccess">Decides who may see plate numbers.</param>
    public GetAllSlotsHandler(IParkingSlotRepository slotRepository, IParkingLotRepository lotRepository, LotAccess lotAccess)
    {
        _slotRepository = slotRepository;
        _lotRepository = lotRepository;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Retrieves parking slots from the database, optionally filtered by lot and floor number, and masks plate numbers for unauthorized callers.
    /// </summary>
    /// <param name="request">The query containing optional floor number, lot identifier, and caller context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching collection of <see cref="ParkingSlotDto"/> items.</returns>
    public async Task<IEnumerable<ParkingSlotDto>> Handle(GetAllSlotsQuery request, CancellationToken cancellationToken)
    {
        IEnumerable<ParkingSlot> slots;
        if (!string.IsNullOrWhiteSpace(request.LotId))
        {
            var search = request.LotId.Trim();
            var lot = Guid.TryParse(search, out var lotGuid)
                ? await _lotRepository.GetByIdAsync(lotGuid, cancellationToken)
                : await _lotRepository.GetByCodeAsync(search, cancellationToken);
            if (lot == null)
            {
                throw new KeyNotFoundException(ErrorCodes.MSG_LOT_NOT_FOUND);
            }

            slots = await _slotRepository.GetSlotsOfLotAsync(lot.Id, request.FloorNumber, cancellationToken);
        }
        else if (request.FloorNumber.HasValue)
        {
            slots = await _slotRepository.GetSlotsByFloorNumberAsync(request.FloorNumber.Value, cancellationToken);
        }
        else
        {
            slots = await _slotRepository.GetAllSlotsAsync(cancellationToken);
        }

        var list = slots.ToList();
        var platesVisible = new Dictionary<Guid, bool>();
        if (request.Caller != null)
        {
            foreach (var lotId in list.Select(s => s.ParkingLotId).Distinct())
            {
                platesVisible[lotId] = await _lotAccess.CanOperateAsync(request.Caller, lotId, cancellationToken);
            }
        }

        return list.Select(s => ParkingSlotDto.From(s, platesVisible.GetValueOrDefault(s.ParkingLotId))).ToList();
    }
}
