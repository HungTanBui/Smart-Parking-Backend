using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Interfaces;

public interface IOcrService
{
    /// <summary>
    /// Reads vehicle details from a registration certificate image.
    /// Returns null when no valid license plate can be read (the caller then asks the user to type it).
    /// </summary>
    Task<OcrVehicleResult?> ExtractCertificateAsync(byte[] imageBytes, string fileName, CancellationToken ct = default);
}
