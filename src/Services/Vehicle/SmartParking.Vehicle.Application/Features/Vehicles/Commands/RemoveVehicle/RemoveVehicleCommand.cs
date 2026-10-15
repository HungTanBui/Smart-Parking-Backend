using MediatR;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;

public record RemoveVehicleCommand(Guid UserId, string VehicleId) : IRequest<bool>;
