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

    /// <summary>
    /// Creates a <see cref="ConflictException"/> with the appropriate message depending on whether the plate is owned by the caller or another account.
    /// </summary>
    /// <param name="ownerUserId">The identifier of the user who currently owns the active vehicle with the plate.</param>
    /// <param name="userId">The identifier of the user attempting to register or update the plate.</param>
    /// <returns>A <see cref="ConflictException"/> describing the duplicate license plate conflict.</returns>
    private static ConflictException ConflictFor(Guid ownerUserId, Guid userId) =>
        new(ownerUserId == userId
            ? ErrorCodes.MSG_PLATE_ALREADY_REGISTERED_BY_YOU
            : ErrorCodes.MSG_PLATE_REGISTERED_BY_ANOTHER_ACCOUNT, ErrorCodes.PlateInUse);
}
