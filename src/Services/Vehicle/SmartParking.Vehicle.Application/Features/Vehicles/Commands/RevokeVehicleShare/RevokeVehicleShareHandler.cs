using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.RevokeVehicleShare;

/// <summary>
/// Handles revoking vehicle access from a shared user.
/// </summary>
public class RevokeVehicleShareHandler : IRequestHandler<RevokeVehicleShareCommand>
{
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleShareRepository _shareRepository;
    private readonly IUserLookupService _userLookupService;
    private readonly IVehicleNotificationSender _notificationSender;

    /// <summary>
    /// Initializes a new instance of <see cref="RevokeVehicleShareHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">Vehicle access helper.</param>
    /// <param name="shareRepository">Vehicle share repository.</param>
    /// <param name="userLookupService">User lookup service.</param>
    /// <param name="notificationSender">Notification sender.</param>
    public RevokeVehicleShareHandler(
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
    public async Task Handle(RevokeVehicleShareCommand request, CancellationToken cancellationToken)
    {
        // 1. Enforce owner authorization
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.OwnerUserId, cancellationToken);

        // 2. Lookup share record
        var share = await _shareRepository.GetByIdAsync(request.ShareId, cancellationToken);
        if (share == null || share.VehicleId != vehicle.Id || share.Status != VehicleShareStatus.Active)
        {
            throw new NotFoundException(VehicleMessages.VehicleShareNotFound);
        }

        // 3. Mark revoked
        share.Revoke();
        _shareRepository.Update(share);
        await _shareRepository.SaveChangesAsync(cancellationToken);

        // 4. Send revocation notification to recipient
        var owner = await _userLookupService.FindUserByIdAsync(request.OwnerUserId, cancellationToken);
        var ownerName = owner?.FullName ?? "Chủ xe";

        _ = _notificationSender.SendVehicleShareRevokedNotificationAsync(
            share.SharedWithUserId,
            ownerName,
            vehicle.LicensePlate,
            share.Id,
            cancellationToken);
    }
}

