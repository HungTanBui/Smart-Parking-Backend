using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.ResendVehicleShare;

/// <summary>
/// Handles re-dispatching vehicle sharing notifications to an active recipient user.
/// </summary>
public class ResendVehicleShareHandler : IRequestHandler<ResendVehicleShareCommand>
{
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleShareRepository _shareRepository;
    private readonly IUserLookupService _userLookupService;
    private readonly IVehicleNotificationSender _notificationSender;

    /// <summary>
    /// Initializes a new instance of <see cref="ResendVehicleShareHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">Vehicle access helper.</param>
    /// <param name="shareRepository">Vehicle share repository.</param>
    /// <param name="userLookupService">User lookup service.</param>
    /// <param name="notificationSender">Notification sender.</param>
    public ResendVehicleShareHandler(
        VehicleAccess vehicleAccess,
        IVehicleShareRepository shareRepository,
        IUserLookupService userLookupService,
        IVehicleNotificationSender notificationSender)
    {
        _vehicleAccess = vehicleAccess;
        _shareRepository = shareRepository;
        _userLookupService = userLookupService;
        _notificationSender = notificationSender;
    }

    /// <inheritdoc/>
    public async Task Handle(ResendVehicleShareCommand request, CancellationToken cancellationToken)
    {
        // 1. Enforce owner authorization
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.OwnerUserId, cancellationToken);

        // 2. Lookup share record
        var share = await _shareRepository.GetByIdAsync(request.ShareId, cancellationToken);
        if (share == null || share.VehicleId != vehicle.Id || share.Status != VehicleShareStatus.Active)
        {
            throw new NotFoundException(VehicleMessages.VehicleShareNotFound);
        }

        // 3. Re-dispatch notification
        var owner = await _userLookupService.FindUserByIdAsync(request.OwnerUserId, cancellationToken);
        var ownerName = owner?.FullName ?? "Chủ xe";

        _ = _notificationSender.SendVehicleShareGrantedNotificationAsync(
            share.SharedWithUserId,
            ownerName,
            vehicle.LicensePlate,
            share.Id,
            cancellationToken);
    }
}

