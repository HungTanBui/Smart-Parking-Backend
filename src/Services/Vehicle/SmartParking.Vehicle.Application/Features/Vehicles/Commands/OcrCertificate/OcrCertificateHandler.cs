using MediatR;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;

public class OcrCertificateHandler : IRequestHandler<OcrCertificateCommand, OcrVehicleResult>
{
    private readonly IOcrService _ocrService;
    private readonly IVehicleCertificateRepository _certificateRepository;

    public OcrCertificateHandler(
        IOcrService ocrService,
        IVehicleCertificateRepository certificateRepository)
    {
        _ocrService = ocrService;
        _certificateRepository = certificateRepository;
    }

    public async Task<OcrVehicleResult> Handle(OcrCertificateCommand request, CancellationToken cancellationToken)
    {
        var result = await _ocrService.ExtractCertificateAsync(
            request.FileBytes,
            request.FileName,
            cancellationToken);

        // Nothing readable: no made-up data and no record saved; the user types the details instead
        if (result == null)
        {
            throw new UnprocessableException(VehicleMessages.CertificateUnreadable);
        }

        // Save OCR log / certificate history
        var certificateRecord = VehicleRegistrationCertificate.Create(
            userId: request.UserId,
            licensePlate: result.LicensePlate,
            vehicleBrand: result.VehicleBrand,
            vehicleModel: result.VehicleModel,
            vehicleColor: result.VehicleColor,
            engineNumber: result.EngineNumber,
            chassisNumber: result.ChassisNumber,
            imageUrl: null,
            rawOcrData: result.RawText
        );

        await _certificateRepository.AddAsync(certificateRecord, cancellationToken);
        await _certificateRepository.SaveChangesAsync(cancellationToken);

        return result;
    }
}
