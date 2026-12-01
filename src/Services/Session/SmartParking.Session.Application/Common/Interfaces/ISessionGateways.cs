using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Common.Interfaces;

public sealed record VisionPlateRecognitionResult(
    bool Success,
    string? Plate,
    bool AutoAccepted,
    double ConfidencePercent,
    string VehicleType,
    string? BodyType,
    string? CroppedImageBase64DataUrl,
    string? ErrorCode,
    string Message);

public interface IVisionPlateRecognizer
{
    /// <summary>
    /// Analyzes vehicle image bytes via AI vision model to extract license plate and confidence scores.
    /// </summary>
    /// <param name="imageBytes">Raw image file bytes.</param>
    /// <param name="contentType">MIME type of the image.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Recognition result containing license plate text and confidence.</returns>
    Task<VisionPlateRecognitionResult> RecognizePlateAsync(
        byte[] imageBytes,
        string contentType,
        CancellationToken cancellationToken = default);
}

public sealed record StoredSessionImage(byte[] Bytes, string ContentType);

public interface ISessionImageStorage
{
    /// <summary>
    /// Uploads an image binary associated with a parking session to persistent storage.
    /// </summary>
    /// <param name="sessionId">The unique session identifier.</param>
    /// <param name="imageKey">The key or suffix describing the image (e.g. 'entry_full').</param>
    /// <param name="content">Raw image bytes.</param>
    /// <param name="contentType">MIME type of the image.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The stored object path or URL.</returns>
    Task<string> UploadAsync(
        Guid sessionId,
        string imageKey,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads an image binary from persistent storage by object path.
    /// </summary>
    /// <param name="objectPath">The path of the stored object.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A <see cref="StoredSessionImage"/> with bytes and MIME type, or null if not found.</returns>
    Task<StoredSessionImage?> DownloadAsync(
        string objectPath,
        CancellationToken cancellationToken = default);
}

public sealed record SlotAvailabilityResult(
    bool IsAvailable,
    Guid SlotId,
    string SlotCode,
    int FloorNumber,
    Guid ParkingLotId,
    SessionPricingSnapshot Pricing);

public sealed record OccupySlotResult(
    bool Success,
    string Message,
    Guid SlotId,
    string SlotCode,
    Guid ParkingLotId,
    SessionPricingSnapshot Pricing);

public sealed record ReleaseSlotResult(
    bool Success,
    string Message);

public sealed record StaffAssignmentCheckResult(
    bool IsAssigned,
    string Message,
    string? LotName);

/// <summary>
/// Result of checking whether a user is the manager (owner) of a parking lot.
/// </summary>
/// <param name="IsManager">True only when Parking confirms the user manages the lot.</param>
/// <param name="Message">Vietnamese reason shown to the caller when the check fails.</param>
public sealed record LotManagerCheckResult(
    bool IsManager,
    string? Message);

public interface IParkingLotGrpcGateway
{
    /// <summary>Releases the old booking hold after check-in uses another slot.</summary>
    /// <param name="slotId">Originally reserved slot.</param>
    /// <param name="reservationId">Booking holding the slot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether Parking accepted the release.</returns>
    Task<bool> ReleaseSlotHoldAsync(Guid slotId, Guid reservationId, string? plateNumber = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks available parking slots and fetches active pricing terms from the Parking service via gRPC.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="preferredSlotCode">Optional preferred slot code requested by user or camera.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Slot availability result and active pricing terms.</returns>
    Task<SlotAvailabilityResult> CheckSlotAvailabilityAsync(
        Guid? parkingLotId,
        string? preferredSlotCode = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Calls the Parking service via gRPC to occupy a slot when a vehicle checks in.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="slotCode">The slot code to occupy.</param>
    /// <param name="licensePlate">The vehicle license plate.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result of slot occupancy including effective pricing snapshot.</returns>
    Task<OccupySlotResult> OccupySlotAsync(
        Guid? parkingLotId,
        string slotCode,
        string licensePlate,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Calls the Parking service via gRPC to release an occupied slot upon vehicle exit.
    /// </summary>
    /// <param name="slotId">The slot ID to release.</param>
    /// <param name="slotCode">The slot code to release.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether the slot was released.</returns>
    Task<ReleaseSlotResult> ReleaseSlotAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases an occupied slot upon check-out with an expected license plate guard so retries never evict a newer vehicle.
    /// Returns <c>null</c> only from unconfigured test doubles for backward-compatible fallback.
    /// </summary>
    /// <param name="slotId">The slot ID to release.</param>
    /// <param name="slotCode">The slot code to release.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="licensePlate">Expected license plate currently associated with the checked-out session.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether Parking confirmed slot release, or <c>null</c> from unconfigured test doubles.</returns>
    Task<ReleaseSlotResult?> ReleaseSlotForPlateAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        string? licensePlate,
        CancellationToken cancellationToken = default) => Task.FromResult<ReleaseSlotResult?>(null);

    /// <summary>
    /// Verifies via gRPC whether a staff member is assigned to manage operations at a given parking lot.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating assignment validity and lot name.</returns>
    Task<StaffAssignmentCheckResult> CheckStaffLotAssignmentAsync(
        Guid staffUserId,
        Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies via gRPC whether a user is the manager of a given parking lot. Fails closed when Parking cannot be reached.
    /// </summary>
    /// <param name="managerUserId">The manager user ID taken from the token.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether the user manages the lot.</returns>
    Task<LotManagerCheckResult> CheckLotManagerAsync(
        Guid managerUserId,
        Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the display name of a parking lot by its identifier via gRPC.
    /// </summary>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The parking lot name if found; otherwise null.</returns>
    Task<string?> GetParkingLotNameAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);
}

public sealed record RegisteredVehicleInfo(
    string VehicleId,
    Guid? OwnerUserId,
    string LicensePlate,
    string VehicleType,
    bool AutoPayment = false);

public interface IVehicleGrpcGateway
{
    /// <summary>
    /// Queries the Vehicle service via gRPC to retrieve registered vehicle information by license plate.
    /// </summary>
    /// <param name="licensePlate">The vehicle license plate string.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Vehicle registration details if found, otherwise null.</returns>
    Task<RegisteredVehicleInfo?> GetVehicleByPlateAsync(
        string licensePlate,
        CancellationToken cancellationToken = default);
}

internal static class ParkingLotGatewayExtensions
{
    /// <summary>
    /// Releases a parking slot using <see cref="IParkingLotGrpcGateway.ReleaseSlotForPlateAsync"/> when implemented,
    /// falling back safely to <see cref="IParkingLotGrpcGateway.ReleaseSlotAsync"/> for legacy test doubles.
    /// </summary>
    /// <param name="gateway">Parking lot gateway.</param>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="slotCode">Slot code.</param>
    /// <param name="parkingLotId">Lot identifier.</param>
    /// <param name="sessionId">Session identifier.</param>
    /// <param name="licensePlate">Expected license plate from the session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Release outcome with explicit failure preserved when Parking refuses or errors.</returns>
    public static async Task<ReleaseSlotResult> ReleaseSlotForPlateSafeAsync(
        this IParkingLotGrpcGateway gateway,
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        string? licensePlate,
        CancellationToken cancellationToken = default)
    {
        var plateResult = await gateway.ReleaseSlotForPlateAsync(
            slotId, slotCode, parkingLotId, sessionId, licensePlate, cancellationToken);
        if (plateResult != null)
        {
            return plateResult;
        }

        var legacyResult = await gateway.ReleaseSlotAsync(slotId, slotCode, parkingLotId, sessionId, cancellationToken);
        return legacyResult ?? new ReleaseSlotResult(true, $"Đã giải phóng ô {slotCode}.");
    }
}
