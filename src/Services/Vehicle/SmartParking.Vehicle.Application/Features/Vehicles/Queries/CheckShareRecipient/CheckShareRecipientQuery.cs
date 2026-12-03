using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.CheckShareRecipient;

/// <summary>
/// Query to verify if a target user is registered in the Identity database and eligible for vehicle sharing.
/// Enforces: user exists in DB, role is strictly User, not self, vehicle exists and owned by caller, not already shared, within 5 shares limit.
/// </summary>
/// <param name="VehicleId">Vehicle unique identifier.</param>
/// <param name="OwnerUserId">Vehicle owner's user identifier.</param>
/// <param name="Email">Recipient email to look up.</param>
public record CheckShareRecipientQuery(
    Guid VehicleId,
    Guid OwnerUserId,
    string Email) : IRequest<CheckRecipientDto>;

