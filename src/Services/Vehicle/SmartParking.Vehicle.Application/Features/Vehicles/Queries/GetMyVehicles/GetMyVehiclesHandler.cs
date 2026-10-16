using MediatR;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;

public class GetMyVehiclesHandler : IRequestHandler<GetMyVehiclesQuery, List<VehicleDto>>
{
    private readonly IVehicleRepository _vehicleRepository;

    public GetMyVehiclesHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<List<VehicleDto>> Handle(GetMyVehiclesQuery request, CancellationToken cancellationToken)
    {
        var vehicles = await _vehicleRepository.GetActiveVehiclesByUserIdAsync(request.UserId, cancellationToken);

        return vehicles.Select(v => new VehicleDto(
            VehicleId: v.VehicleCode,
            LicensePlate: v.LicensePlate,
            EngineType: v.EngineType,
            VehicleBrand: v.VehicleBrand,
            VehicleModel: v.VehicleModel,
            CustomName: v.CustomName,
            VehicleColor: v.VehicleColor,
            AutoPayment: v.AutoPayment,
            Id: v.Id,
            IsActive: v.IsActive
        )).ToList();
    }
}
