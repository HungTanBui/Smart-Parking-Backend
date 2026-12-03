using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.Application.Interfaces;

public interface IOcrService
{
    /// <summary>
    /// Reads vehicle details from a registration certificate image.
    /// Returns null when unreadable and throws when the vision service is unavailable.
    /// </summary>
    /// <param name="imageBytes">The uploaded image bytes.</param>
    /// <param name="fileName">The uploaded file name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The extracted values, or null if unreadable.</returns>
    Task<OcrVehicleResult?> ExtractCertificateAsync(byte[] imageBytes, string fileName, CancellationToken ct = default);
}
