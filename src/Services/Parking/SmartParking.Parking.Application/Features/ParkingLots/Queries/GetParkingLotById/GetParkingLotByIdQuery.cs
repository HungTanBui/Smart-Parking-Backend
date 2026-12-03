using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;

/// <summary>Lot detail with slot statistics. A deactivated lot is 404 for everyone except admins.</summary>
public record GetParkingLotByIdQuery(Guid LotId, bool CallerIsAdmin) : IRequest<ParkingLotDto>;
