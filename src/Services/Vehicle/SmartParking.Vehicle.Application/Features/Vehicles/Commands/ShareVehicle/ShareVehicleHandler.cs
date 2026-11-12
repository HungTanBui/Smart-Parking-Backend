using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;

/// <summary>
/// Handles sharing a vehicle with another registered user.
/// Requires registered account in Identity DB, enforces max 5 shares, and sends dual-channel notification.
/// </summary>
public class ShareVehicleHandler : IRequestHandler<ShareVehicleCommand, VehicleShareDto>
{
    private const int MaxSharesPerVehicle = 5;

    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleShareRepository _shareRepository;
    private readonly IUserLookupService _userLookupService;
    private readonly IVehicleNotificationSender _notificationSender;

    /// <summary>
    /// Initializes a new instance of <see cref="ShareVehicleHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">Vehicle access helper.</param>
    /// <param name="shareRepository">Vehicle share repository.</param>
    /// <param name="userLookupService">User lookup service via Identity.</param>
    /// <param name="notificationSender">Vehicle notification sender.</param>
    public ShareVehicleHandler(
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
    public async Task<VehicleShareDto> Handle(ShareVehicleCommand request, CancellationToken cancellationToken)
    {
        // 1. Enforce owner authorization
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.OwnerUserId, cancellationToken);

        // 2. Lookup recipient user in Identity service
        var recipientUser = await _userLookupService.FindUserByEmailAsync(request.RecipientEmail, cancellationToken);
        if (recipientUser == null)
        {
            throw new NotFoundException(VehicleMessages.UserNotFound);
        }

        // Restrict sharing strictly to standard User role accounts
        if (!string.Equals(recipientUser.Role, "User", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(VehicleMessages.OnlyUserRoleAllowed);
        }

        // 3. Reject sharing to self
        if (recipientUser.UserId == request.OwnerUserId)
        {
            throw new BusinessRuleException(VehicleMessages.CannotShareToSelf);
        }

        // 4. Check active shares count limit (max 5)
        var activeCount = await _shareRepository.CountActiveSharesByVehicleIdAsync(request.VehicleId, cancellationToken);
        if (activeCount >= MaxSharesPerVehicle)
        {
            throw new BusinessRuleException(VehicleMessages.MaxSharesReached);
        }

        // 5. Check duplicate active share
        var existingShare = await _shareRepository.GetActiveShareByVehicleAndEmailAsync(request.VehicleId, request.RecipientEmail, cancellationToken);
        if (existingShare != null)
        {
            throw new ConflictException(VehicleMessages.VehicleAlreadySharedWithUser);
        }

        // 6. Create active VehicleShare entity
        var displayName = string.IsNullOrWhiteSpace(request.RecipientName)
            ? recipientUser.FullName
            : request.RecipientName.Trim();

        var share = VehicleShare.Create(
            vehicle.Id,
            request.OwnerUserId,
            recipientUser.UserId,
            recipientUser.Email,
            displayName);

        await _shareRepository.AddAsync(share, cancellationToken);
        await _shareRepository.SaveChangesAsync(cancellationToken);

        // 7. Dispatch notification via Email and In-App
        var owner = await _userLookupService.FindUserByIdAsync(request.OwnerUserId, cancellationToken);
        var ownerName = owner?.FullName ?? "Chủ xe";

        _ = _notificationSender.SendVehicleShareGrantedNotificationAsync(
            recipientUser.UserId,
            ownerName,
            vehicle.LicensePlate,
            share.Id,
            cancellationToken);

        return VehicleShareDto.From(share);
    }
}

