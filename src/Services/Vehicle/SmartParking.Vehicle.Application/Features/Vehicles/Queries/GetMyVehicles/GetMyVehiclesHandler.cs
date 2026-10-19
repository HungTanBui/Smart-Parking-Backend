using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;

public class GetMyVehiclesHandler : IRequestHandler<GetMyVehiclesQuery, List<VehicleDto>>
{
    private readonly VehicleAccess _vehicleAccess;

    public GetMyVehiclesHandler(VehicleAccess vehicleAccess)
    {
        _vehicleAccess = vehicleAccess;
    }

    public async Task<List<VehicleDto>> Handle(GetMyVehiclesQuery request, CancellationToken cancellationToken)
    {
        var vehicles = await _vehicleAccess.GetViewableAsync(request.UserId, cancellationToken);

        return vehicles.Select(v => VehicleDto.From(v, request.UserId)).ToList();
    }
}
