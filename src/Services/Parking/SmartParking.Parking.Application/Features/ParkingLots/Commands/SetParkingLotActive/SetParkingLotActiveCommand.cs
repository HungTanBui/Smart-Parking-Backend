using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.SetParkingLotActive;

/// <summary>
/// Deactivate (IsActive = false, hidden from the public list, data kept — OR-LOT-08) or activate a lot again.
/// </summary>
public record SetParkingLotActiveCommand(
    Guid LotId,
    Guid AdminId,
    bool Active
) : IRequest<ParkingLotDto>;
