using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Interfaces;

public interface IOcrService
{
    Task<OcrVehicleResult> ExtractCertificateAsync(byte[] imageBytes, string fileName, CancellationToken ct = default);
}
