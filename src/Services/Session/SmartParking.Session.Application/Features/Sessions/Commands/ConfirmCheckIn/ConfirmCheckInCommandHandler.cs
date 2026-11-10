using MediatR;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;

/// <summary>
/// Handler for <see cref="ConfirmCheckInCommand"/> creating an active parking session.
/// </summary>
public class ConfirmCheckInCommandHandler : IRequestHandler<ConfirmCheckInCommand, ParkingSessionDto>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly IVehicleGrpcGateway _vehicleGateway;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="sessionRepository">Sessions.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="imageStorage">Image storage.</param>
    /// <param name="parkingLotGateway">Parking gRPC gateway.</param>
    /// <param name="vehicleGateway">Vehicle gRPC gateway.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    public ConfirmCheckInCommandHandler(
        IParkingSessionRepository sessionRepository,
        IUnitOfWork unitOfWork,
        ISessionImageStorage imageStorage,
        IParkingLotGrpcGateway parkingLotGateway,
        IVehicleGrpcGateway vehicleGateway,
        INotificationSender notifications)
    {
        _notifications = notifications;
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
        _imageStorage = imageStorage;
        _parkingLotGateway = parkingLotGateway;
        _vehicleGateway = vehicleGateway;
    }

    /// <summary>
    /// Opens a session, occupies the slot and notifies the registered owner after commit.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resulting DTO.</returns>
    public async Task<ParkingSessionDto> Handle(ConfirmCheckInCommand request, CancellationToken cancellationToken)
    {
        var normalizedPlate = LicensePlateNormalizer.Normalize(request.LicensePlate);
        if (string.IsNullOrWhiteSpace(normalizedPlate))
        {
            throw new BadRequestException("Biển số xe vào không hợp lệ.");
        }

        // BR-SPOT-05: A vehicle can have only one open parking session at a time
        var existingSession = await _sessionRepository.GetActiveByNormalizedPlateAsync(
            normalizedPlate,
            parkingLotId: null,
            cancellationToken);

        if (existingSession != null)
        {
            throw new ConflictException(
                $"Xe mang biển số {existingSession.EntryLicensePlate} đang có phiên gửi xe hoạt động tại ô {existingSession.SlotCode}.");
        }

        var sessionId = Guid.NewGuid();
        var formattedPlate = LicensePlateNormalizer.FormatDisplay(request.LicensePlate);

        // 1. Occupy slot in Parking Service via gRPC (also triggers SignalR broadcast to 3D/2D map)
        var occupyResult = await _parkingLotGateway.OccupySlotAsync(
            request.ParkingLotId,
            request.AssignedSlot,
            formattedPlate,
            sessionId,
            cancellationToken);

        if (!occupyResult.Success)
        {
            throw new BadRequestException(
                string.IsNullOrWhiteSpace(occupyResult.Message)
                    ? $"Không thể xếp xe vào ô {request.AssignedSlot}."
                    : occupyResult.Message);
        }

        // 2. Check if vehicle belongs to a registered member in Vehicle Service via gRPC
        var registeredVehicle = await _vehicleGateway.GetVehicleByPlateAsync(formattedPlate, cancellationToken);

        // 3. Upload Entry Full Image & Entry Cropped Plate Image
        var entryFullPath = string.Empty;
        if (request.FullImageBytes is { Length: > 0 })
        {
            entryFullPath = await _imageStorage.UploadAsync(
                sessionId,
                "entry-full",
                request.FullImageBytes,
                request.FullImageContentType ?? "image/jpeg",
                cancellationToken);
        }

        string? entryPlatePath = null;
        var croppedBytes = TryDecodeDataUrl(request.CroppedPlateDataUrl, out var croppedContentType);
        if (croppedBytes is { Length: > 0 })
        {
            entryPlatePath = await _imageStorage.UploadAsync(
                sessionId,
                "entry-plate",
                croppedBytes,
                croppedContentType,
                cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(entryFullPath))
        {
            entryPlatePath = entryFullPath;
        }

        // 4. Create & persist ParkingSession in SmartParking_Session DB
        var session = ParkingSession.CreateCheckIn(
            id: sessionId,
            parkingLotId: occupyResult.ParkingLotId,
            slotId: occupyResult.SlotId,
            slotCode: occupyResult.SlotCode,
            entryLicensePlate: formattedPlate,
            entryFullImagePath: entryFullPath,
            entryCroppedPlatePath: entryPlatePath,
            entryConfidence: request.Confidence,
            entryAutoAccepted: request.AutoAccepted,
            pricing: occupyResult.Pricing,
            vehicleType: "Car",
            bodyType: request.BodyType,
            registeredVehicleId: registeredVehicle?.VehicleId,
            ownerUserId: registeredVehicle?.OwnerUserId,
            checkInStaffId: request.StaffUserId,
            checkInStaffName: request.StaffName);

        await _sessionRepository.AddAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (SessionNotifications.CheckedIn(session) is { } notification)
        {
            await _notifications.SendAsync(notification, cancellationToken);
        }

        return ParkingSessionDto.From(session);
    }

    public static byte[]? TryDecodeDataUrl(string? dataUrlOrBase64, out string contentType)
    {
        contentType = "image/jpeg";
        if (string.IsNullOrWhiteSpace(dataUrlOrBase64))
        {
            return null;
        }

        var raw = dataUrlOrBase64.Trim();
        if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIdx = raw.IndexOf(',');
            if (commaIdx < 0)
            {
                return null;
            }

            var header = raw[5..commaIdx];
            var semiIdx = header.IndexOf(';');
            if (semiIdx > 0)
            {
                contentType = header[..semiIdx];
            }

            raw = raw[(commaIdx + 1)..];
        }

        try
        {
            return Convert.FromBase64String(raw);
        }
        catch
        {
            return null;
        }
    }
}
