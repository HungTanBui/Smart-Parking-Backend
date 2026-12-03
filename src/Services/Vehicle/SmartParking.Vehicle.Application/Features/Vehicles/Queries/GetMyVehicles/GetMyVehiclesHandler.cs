using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;

/// <summary>
/// Retrieves all active vehicles accessible to the user (owned + shared).
/// Populates sharedBy with the owner's name for shared vehicles.
/// </summary>
public class GetMyVehiclesHandler : IRequestHandler<GetMyVehiclesQuery, List<VehicleDto>>
{
    private readonly VehicleAccess _vehicleAccess;
    private readonly IUserLookupService? _userLookupService;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMyVehiclesHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">The vehicle access helper.</param>
    /// <param name="userLookupService">Optional user lookup service for resolving owner names.</param>
    public GetMyVehiclesHandler(VehicleAccess vehicleAccess, IUserLookupService? userLookupService = null)
    {
        _vehicleAccess = vehicleAccess;
        _userLookupService = userLookupService;
    }

    /// <inheritdoc/>
    public async Task<List<VehicleDto>> Handle(GetMyVehiclesQuery request, CancellationToken cancellationToken)
    {
        var vehicles = await _vehicleAccess.GetViewableAsync(request.UserId, cancellationToken);
        var dtos = new List<VehicleDto>(vehicles.Count);

        foreach (var v in vehicles)
        {
            string? sharedBy = null;
            if (v.UserId != request.UserId && _userLookupService != null)
            {
                var owner = await _userLookupService.FindUserByIdAsync(v.UserId, cancellationToken);
                sharedBy = owner?.FullName ?? "Chủ xe";
            }
            dtos.Add(VehicleDto.From(v, request.UserId, sharedBy));
        }

        return dtos;
    }
}
