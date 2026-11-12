using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.CheckShareRecipient;

/// <summary>
/// Handles checking if a recipient user exists in Identity DB and is eligible for vehicle access sharing.
/// </summary>
public class CheckShareRecipientHandler : IRequestHandler<CheckShareRecipientQuery, CheckRecipientDto>
{
    private const int MaxSharesPerVehicle = 5;

    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleShareRepository _shareRepository;
    private readonly IUserLookupService _userLookupService;

    /// <summary>
    /// Initializes a new instance of <see cref="CheckShareRecipientHandler"/>.
    /// </summary>
    /// <param name="vehicleAccess">The vehicle access helper.</param>
    /// <param name="shareRepository">The vehicle share repository.</param>
    /// <param name="userLookupService">User lookup service via Identity.</param>
    public CheckShareRecipientHandler(
        VehicleAccess vehicleAccess,
        IVehicleShareRepository shareRepository,
        IUserLookupService userLookupService)
    {
        _vehicleAccess = vehicleAccess;
        _shareRepository = shareRepository;
        _userLookupService = userLookupService;
    }

    /// <inheritdoc/>
    public async Task<CheckRecipientDto> Handle(CheckShareRecipientQuery request, CancellationToken cancellationToken)
    {
        // 1. Enforce owner authorization
        await _vehicleAccess.GetManageableAsync(request.VehicleId, request.OwnerUserId, cancellationToken);

        var trimmedEmail = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedEmail))
        {
            throw new BusinessRuleException(VehicleMessages.InvalidInputValue);
        }

        // 2. Lookup recipient in Identity DB
        var recipientUser = await _userLookupService.FindUserByEmailAsync(trimmedEmail, cancellationToken);
        if (recipientUser == null)
        {
            throw new NotFoundException(VehicleMessages.UserNotFound);
        }

        // 3. Enforce role restriction: strictly User role only
        if (!string.Equals(recipientUser.Role, "User", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(VehicleMessages.OnlyUserRoleAllowed);
        }

        // 4. Reject sharing to self
        if (recipientUser.UserId == request.OwnerUserId)
        {
            throw new BusinessRuleException(VehicleMessages.CannotShareToSelf);
        }

        // 5. Check active shares count limit (max 5)
        var activeCount = await _shareRepository.CountActiveSharesByVehicleIdAsync(request.VehicleId, cancellationToken);
        if (activeCount >= MaxSharesPerVehicle)
        {
            throw new BusinessRuleException(VehicleMessages.MaxSharesReached);
        }

        // 6. Check duplicate active share
        var existingShare = await _shareRepository.GetActiveShareByVehicleAndEmailAsync(request.VehicleId, trimmedEmail, cancellationToken);
        if (existingShare != null)
        {
            throw new ConflictException(VehicleMessages.VehicleAlreadySharedWithUser);
        }

        return new CheckRecipientDto(
            recipientUser.UserId,
            recipientUser.Email,
            recipientUser.FullName,
            recipientUser.Role);
    }
}

