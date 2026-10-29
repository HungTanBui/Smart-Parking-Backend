using MediatR;
using SmartParking.Session.Application.DTOs;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;

/// <summary>
/// Command to confirm vehicle check-in and allocate a parking slot.
/// </summary>
public sealed record ConfirmCheckInCommand(
    string LicensePlate,
    string AssignedSlot,
    double Confidence,
    bool AutoAccepted,
    byte[]? FullImageBytes,
    string? FullImageContentType,
    string? CroppedPlateDataUrl,
    string? BodyType = null,
    Guid? ParkingLotId = null,
    Guid? StaffUserId = null,
    string? StaffName = null) : IRequest<ParkingSessionDto>;
