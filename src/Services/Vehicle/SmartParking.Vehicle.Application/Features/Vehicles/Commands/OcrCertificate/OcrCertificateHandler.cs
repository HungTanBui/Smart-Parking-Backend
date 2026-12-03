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

    /// <summary>Reads a certificate and saves the four extracted values.</summary>
    /// <param name="request">The certificate image and owner.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The extracted values and fields needing review.</returns>
    public async Task<OcrVehicleResult> Handle(OcrCertificateCommand request, CancellationToken cancellationToken)
    {
        var result = await _ocrService.ExtractCertificateAsync(
            request.FileBytes,
            request.FileName,
            cancellationToken);

        // Nothing readable: no made-up data and no record saved; the user types the details instead
        if (result == null)
        {
            throw new UnprocessableException(ErrorCodes.MSG_CERTIFICATE_UNREADABLE);
        }

        // Save OCR log / certificate history
        var certificateRecord = VehicleRegistrationCertificate.Create(
            userId: request.UserId,
            licensePlate: result.LicensePlate,
            vehicleBrand: result.VehicleBrand,
            vehicleModel: result.VehicleModel,
            vehicleColor: result.VehicleColor,
            engineNumber: null,
            chassisNumber: null,
            imageUrl: null,
            rawOcrData: null
        );

        await _certificateRepository.AddAsync(certificateRecord, cancellationToken);
        await _certificateRepository.SaveChangesAsync(cancellationToken);

        return result;
    }
}
