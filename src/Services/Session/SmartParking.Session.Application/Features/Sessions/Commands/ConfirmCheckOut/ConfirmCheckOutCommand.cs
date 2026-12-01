using MediatR;
using SmartParking.Session.Application.DTOs;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Command to confirm vehicle check-out, record exit details, and release parking slot.
/// The fee is always computed by the server; <paramref name="TotalFeeVnd"/> is used only when
/// <paramref name="CallerRole"/> is Manager or Admin and <paramref name="FeeOverrideReason"/> is given.
/// </summary>
/// <param name="SessionId">The session to close; when given, no other lookup is tried.</param>
/// <param name="EntryLicensePlate">The entry plate picked by the operator.</param>
/// <param name="ExitLicensePlate">The plate read at the exit lane.</param>
/// <param name="AssignedSlot">The slot code, used to find the session only when no session ID or entry plate is given and a lot is set.</param>
/// <param name="Confidence">Recognition confidence of the exit plate.</param>
/// <param name="TotalFeeVnd">Requested fee override in VND.</param>
/// <param name="FullImageBytes">The exit lane photo.</param>
/// <param name="FullImageContentType">Content type sent by the client; ignored, the type is detected from the bytes.</param>
/// <param name="CroppedPlateDataUrl">The cropped plate as a data URL.</param>
/// <param name="ParkingLotId">The lot of the operator; the session must belong to it.</param>
/// <param name="StaffUserId">The operator user ID.</param>
/// <param name="StaffName">The operator display name.</param>
/// <param name="CallerRole">The operator role from the token.</param>
/// <param name="FeeOverrideReason">Why the fee is overridden; required for an override.</param>
/// <param name="ConfirmPlateMismatch">True when the operator confirms closing a session whose exit plate differs from the entry plate.</param>
/// <param name="ExitTicketCode">The walk-in ticket number or monthly pass code shown at the exit (whole code or last 6 characters).</param>
/// <param name="LostTicketReason">Why a walk-in leaves without its ticket; required instead of the code, stored on the session.</param>
/// <param name="LostTicketDocumentIds">Identity document images already uploaded for this session.</param>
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
    string? StaffName = null,
    string? CallerRole = null,
    string? FeeOverrideReason = null,
    bool ConfirmPlateMismatch = false,
    string? ExitTicketCode = null,
    string? LostTicketReason = null,
    IReadOnlyList<Guid>? LostTicketDocumentIds = null) : IRequest<ParkingSessionDto>;
