using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleShares;

/// <summary>
/// Handles retrieving all active shares for a vehicle.
/// Only the owner is permitted to view the shared users.
/// </summary>
public class GetVehicleSharesHandler : IRequestHandler<GetVehicleSharesQuery, List<VehicleShareDto>>
{
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleShareRepository _shareRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetVehicleSharesHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">The vehicle access helper.</param>
    /// <param name="shareRepository">The vehicle share repository.</param>
    public GetVehicleSharesHandler(VehicleAccess vehicleAccess, IVehicleShareRepository shareRepository)
    {
        _vehicleAccess = vehicleAccess;
        _shareRepository = shareRepository;
    }

    /// <inheritdoc/>
    public async Task<List<VehicleShareDto>> Handle(GetVehicleSharesQuery request, CancellationToken cancellationToken)
    {
        // Enforce owner authorization (throws NotFoundException if caller is not the owner)
        await _vehicleAccess.GetManageableAsync(request.VehicleId, request.OwnerUserId, cancellationToken);

        var shares = await _shareRepository.GetActiveSharesByVehicleIdAsync(request.VehicleId, cancellationToken);
        return shares.Select(VehicleShareDto.From).ToList();
    }
}

