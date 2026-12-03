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

/// <summary>Stores and deletes encrypted lost-ticket documents in private storage.</summary>
public interface ILostTicketDocumentStorage
{
    /// <summary>Uploads encrypted bytes to the private document bucket.</summary>
    /// <param name="sessionId">Owning session.</param><param name="documentId">Document identifier.</param><param name="content">Encrypted bytes.</param><param name="cancellationToken">Cancellation token.</param><returns>Private object path.</returns>
    Task<string> UploadAsync(Guid sessionId, Guid documentId, byte[] content, CancellationToken cancellationToken = default);
    /// <summary>Downloads encrypted bytes by private object path.</summary>
    /// <param name="objectPath">Private path.</param><param name="cancellationToken">Cancellation token.</param><returns>Encrypted bytes or null.</returns>
    Task<byte[]?> DownloadEncryptedAsync(string objectPath, CancellationToken cancellationToken = default);
    /// <summary>Deletes an encrypted object from the private bucket.</summary>
    /// <param name="objectPath">Private path.</param><param name="cancellationToken">Cancellation token.</param><returns>Asynchronous delete operation.</returns>
    Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default);
}

/// <summary>Protects identity document bytes with authenticated encryption.</summary>
public interface ILostTicketDocumentProtector
{
    /// <summary>Gets the active encryption key identifier.</summary><returns>Active key identifier.</returns>
    string ActiveKeyId { get; }
    /// <summary>Encrypts plain image bytes with the active AES-GCM key.</summary><param name="plainBytes">Plain image bytes.</param><returns>Nonce, tag, and ciphertext.</returns>
    byte[] Encrypt(byte[] plainBytes);
    /// <summary>Decrypts stored bytes with the named AES-GCM key.</summary><param name="encryptedBytes">Nonce, tag, and ciphertext.</param><param name="keyId">Encryption key identifier.</param><returns>Plain image bytes.</returns>
    byte[] Decrypt(byte[] encryptedBytes, string keyId);
}

/// <summary>Persists lost-ticket document metadata and lifecycle changes.</summary>
public interface ILostTicketDocumentRepository
{
    /// <summary>Gets a session and its active status.</summary><param name="sessionId">Session identifier.</param><param name="cancellationToken">Cancellation token.</param><returns>True when active, false when found inactive, or null when missing.</returns>
    Task<bool?> IsSessionActiveAsync(Guid sessionId, CancellationToken cancellationToken = default);
    /// <summary>Adds a document.</summary><param name="document">Document entity.</param><param name="cancellationToken">Cancellation token.</param><returns>Asynchronous add operation.</returns>
    Task AddAsync(SmartParking.Session.Domain.Entities.LostTicketDocument document, CancellationToken cancellationToken = default);
    /// <summary>Gets valid, unexpired, undeleted document ids belonging to a session.</summary>
    /// <param name="sessionId">Session identifier.</param>
    /// <param name="documentIds">Requested document identifiers.</param>
    /// <param name="nowUtc">Current UTC timestamp used to reject expired documents.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ids belonging to that session that are not deleted and not expired.</returns>
    Task<IReadOnlyCollection<Guid>> GetValidIdsAsync(Guid sessionId, IReadOnlyCollection<Guid> documentIds, DateTime nowUtc, CancellationToken cancellationToken = default);
    /// <summary>Gets a document for viewing under the specified session.</summary><param name="sessionId">Session identifier.</param><param name="documentId">Document identifier.</param><param name="nowUtc">Current time.</param><param name="cancellationToken">Cancellation token.</param><returns>Eligible document or null.</returns>
    Task<SmartParking.Session.Domain.Entities.LostTicketDocument?> GetViewableAsync(Guid sessionId, Guid documentId, DateTime nowUtc, CancellationToken cancellationToken = default);
    /// <summary>Gets expired, undeleted documents.</summary><param name="nowUtc">Current time.</param><param name="cancellationToken">Cancellation token.</param><returns>Expired documents.</returns>
    Task<IReadOnlyList<SmartParking.Session.Domain.Entities.LostTicketDocument>> GetExpiredAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
    /// <summary>Gets every document row of a session, deleted and expired included, in upload order.</summary><param name="sessionId">Session identifier.</param><param name="cancellationToken">Cancellation token.</param><returns>The session's document rows.</returns>
    Task<IReadOnlyList<SmartParking.Session.Domain.Entities.LostTicketDocument>> GetBySessionAsync(Guid sessionId, CancellationToken cancellationToken = default);
    /// <summary>Marks a document as deleted and saves changes.</summary><param name="document">Document entity.</param><param name="deletedAtUtc">Deletion time.</param><param name="cancellationToken">Cancellation token.</param><returns>Asynchronous save operation.</returns>
    Task MarkDeletedAsync(SmartParking.Session.Domain.Entities.LostTicketDocument document, DateTime deletedAtUtc, CancellationToken cancellationToken = default);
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

    /// <summary>Validates or commits an idempotent wrong-slot release in Parking.</summary>
    /// <param name="lotId">Lot identifier.</param>
    /// <param name="slotId">Assigned slot identifier.</param>
    /// <param name="misplacedCode">Slot where staff observed the vehicle.</param>
    /// <param name="plate">Plate of the wrong-slot vehicle.</param>
    /// <param name="violationId">Operation identifier, or null to validate without writing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Parking's validation or release result.</returns>
    Task<WrongSlotRelease> ReleaseWrongSlotAsync(Guid lotId, Guid slotId, string misplacedCode,
        string plate, Guid? violationId, CancellationToken cancellationToken) =>
        Task.FromResult(new WrongSlotRelease(false, "Không thể xử lý gỡ ô.", null));

    /// <summary>
    /// Validates a misplaced slot and places an internal penalty hold on an available penalty-zone slot via gRPC.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="misplacedSlotCode">Slot code where the vehicle was found parked.</param>
    /// <param name="licensePlate">License plate of the wrong-slot vehicle.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Assignment result including misplaced slot and assigned penalty slot details.</returns>
    Task<AssignPenaltySlotResult> AssignPenaltySlotAsync(
        Guid parkingLotId,
        string misplacedSlotCode,
        string licensePlate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new AssignPenaltySlotResult(false, "Chưa cấu hình cổng kết nối Parking gRPC."));

    /// <summary>
    /// Marks the assigned penalty-zone slot as occupied and releases the original slot via gRPC.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="originalSlotId">Original slot identifier of the session.</param>
    /// <param name="targetPenaltySlotId">Assigned penalty-zone slot identifier.</param>
    /// <param name="misplacedSlotId">Misplaced slot identifier.</param>
    /// <param name="licensePlate">Vehicle license plate.</param>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion result.</returns>
    Task<CompleteRelocationResult> CompleteRelocationAsync(
        Guid parkingLotId,
        Guid originalSlotId,
        Guid targetPenaltySlotId,
        Guid misplacedSlotId,
        string licensePlate,
        Guid sessionId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new CompleteRelocationResult(false, "Chưa cấu hình cổng kết nối Parking gRPC."));

    /// <summary>
    /// Releases an internal penalty hold back to available when a wrong-slot report is cancelled or rolled back.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="targetPenaltySlotId">Penalty-zone slot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Release result.</returns>
    Task<ReleasePenaltyHoldResult> ReleasePenaltyHoldAsync(
        Guid parkingLotId,
        Guid targetPenaltySlotId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ReleasePenaltyHoldResult(true, "Không có thao tác giải phóng."));

    /// <summary>
    /// Lists distinct staff and lot-manager user identifiers currently assigned to the specified parking lot.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Distinct user identifiers for staff and manager alerts, or empty on failure.</returns>
    Task<IReadOnlyList<Guid>> ListLotStaffUserIdsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
}

/// <summary>Result of assigning and holding a penalty-zone slot via Parking gRPC.</summary>
public sealed record AssignPenaltySlotResult(
    bool Success,
    string Message,
    Guid? MisplacedSlotId = null,
    string? MisplacedSlotCode = null,
    Guid? TargetPenaltySlotId = null,
    string? TargetPenaltySlotCode = null);

/// <summary>Result of completing wrong-slot vehicle relocation via Parking gRPC.</summary>
public sealed record CompleteRelocationResult(bool Success, string Message);

/// <summary>Result of releasing a penalty-zone slot hold via Parking gRPC.</summary>
public sealed record ReleasePenaltyHoldResult(bool Success, string Message);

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

/// <summary>Parking's response for validating or releasing a wrong-slot vehicle's assignment.</summary>
public sealed record WrongSlotRelease(bool Success, string Message, Guid? MisplacedSlotId);
