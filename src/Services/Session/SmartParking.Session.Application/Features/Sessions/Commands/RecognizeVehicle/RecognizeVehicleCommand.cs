using MediatR;
using SmartParking.Session.Application.DTOs;

namespace SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;

/// <summary>
/// Command to recognize license plate from image bytes and match against parking lot session data.
/// </summary>
public sealed record RecognizeVehicleCommand(
    byte[] ImageBytes,
    string ContentType,
    string Mode,
    Guid? ParkingLotId = null,
    Guid? StaffUserId = null) : IRequest<RecognitionResponseDto>;
