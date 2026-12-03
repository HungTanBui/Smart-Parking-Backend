using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.UploadVehicleImage;

public record UploadVehicleImageCommand(
    Guid UserId,
    Guid VehicleId,
    byte[] Content
) : IRequest<VehicleDto>;
