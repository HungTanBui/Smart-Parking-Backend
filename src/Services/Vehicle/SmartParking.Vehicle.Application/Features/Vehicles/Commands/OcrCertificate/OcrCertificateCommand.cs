using MediatR;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;

public record OcrCertificateCommand(
    Guid UserId,
    byte[] FileBytes,
    string FileName,
    string? ContentType
) : IRequest<OcrVehicleResult>;
