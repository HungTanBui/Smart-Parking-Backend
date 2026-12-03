using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleById;

public class GetVehicleByIdHandler : IRequestHandler<GetVehicleByIdQuery, VehicleDto>
{
    private readonly VehicleAccess _vehicleAccess;

    public GetVehicleByIdHandler(VehicleAccess vehicleAccess)
    {
        _vehicleAccess = vehicleAccess;
    }

    public async Task<VehicleDto> Handle(GetVehicleByIdQuery request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleAccess.GetViewableAsync(request.VehicleId, request.UserId, cancellationToken);
        return VehicleDto.From(vehicle, request.UserId);
    }
}
