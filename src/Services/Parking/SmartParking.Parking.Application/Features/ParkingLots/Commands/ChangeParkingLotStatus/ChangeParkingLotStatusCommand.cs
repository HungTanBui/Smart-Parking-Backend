using MediatR;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;

/// <param name="Status">"Open", "Closed" or "Maintenance".</param>
public record ChangeParkingLotStatusCommand(
    Guid LotId,
    Guid AdminId,
    string? Status,
    string? Reason
) : IRequest<ParkingLotDto>;
