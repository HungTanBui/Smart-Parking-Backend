using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Common.Validation;

/// <summary>
/// A plate may belong to only one active vehicle in the whole system (one owner per vehicle).
/// </summary>
public static class PlateUniqueness
{
    /// <summary>Throws 409 when another active vehicle already holds the plate.</summary>
    public static async Task EnsureAvailableAsync(
        IVehicleRepository repository,
        string normalizedPlate,
        Guid userId,
        Guid? excludeVehicleId,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByNormalizedLicensePlateAsync(normalizedPlate, cancellationToken);
        if (existing == null || existing.Id == excludeVehicleId)
            return;

        throw ConflictFor(existing.UserId, userId);
    }

    /// <summary>
    /// Maps a unique-index violation (lost race with a concurrent request) to the right conflict message.
    /// </summary>
    public static async Task<ConflictException> ConflictAfterRaceAsync(
        IVehicleRepository repository,
        string normalizedPlate,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var existing = await repository.GetByNormalizedLicensePlateAsync(normalizedPlate, cancellationToken);
        return existing != null
            ? ConflictFor(existing.UserId, userId)
            : new ConflictException(ErrorCodes.MSG_PLATE_REGISTERED_BY_ANOTHER_ACCOUNT, ErrorCodes.PlateInUse);
    }

    private static ConflictException ConflictFor(Guid ownerUserId, Guid userId) =>
        new(ownerUserId == userId
            ? ErrorCodes.MSG_PLATE_ALREADY_REGISTERED_BY_YOU
            : ErrorCodes.MSG_PLATE_REGISTERED_BY_ANOTHER_ACCOUNT, ErrorCodes.PlateInUse);
}
