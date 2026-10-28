using MediatR;
using SmartParking.Session.Application.DTOs;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Command to confirm vehicle check-out, record exit details, and release parking slot.
/// </summary>
public sealed record ConfirmCheckOutCommand(
    Guid? SessionId,
    string EntryLicensePlate,
    string ExitLicensePlate,
    string? AssignedSlot,
    double Confidence,
    long? TotalFeeVnd,
    byte[]? FullImageBytes,
    string? FullImageContentType,
    string? CroppedPlateDataUrl,
    Guid? ParkingLotId = null,
    Guid? StaffUserId = null,
    string? StaffName = null) : IRequest<ParkingSessionDto>;
