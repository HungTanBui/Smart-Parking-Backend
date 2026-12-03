using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleImage;

/// <summary>
/// Images are private: the API checks access, then streams the image from storage
/// (no public link is ever returned).
/// </summary>
public class GetVehicleImageHandler : IRequestHandler<GetVehicleImageQuery, VehicleImageContent>
{
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleImageStorage _imageStorage;

    public GetVehicleImageHandler(VehicleAccess vehicleAccess, IVehicleImageStorage imageStorage)
    {
        _vehicleAccess = vehicleAccess;
        _imageStorage = imageStorage;
    }

    public async Task<VehicleImageContent> Handle(GetVehicleImageQuery request, CancellationToken cancellationToken)
    {
        if (!_imageStorage.IsConfigured)
        {
            throw new ServiceUnavailableException(VehicleMessages.ImageStorageNotConfigured);
        }

        var vehicle = await _vehicleAccess.GetViewableAsync(request.VehicleId, request.UserId, cancellationToken);
        if (vehicle.ImageObjectPath == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_IMAGE_NOT_FOUND);
        }

        // Image missing in storage (deleted outside the app) -> 404, not 500
        var image = await _imageStorage.DownloadAsync(vehicle.ImageObjectPath, cancellationToken);
        return image ?? throw new NotFoundException(ErrorCodes.MSG_IMAGE_NOT_FOUND);
    }
}
