using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Tests.Infrastructure;

public sealed class FakeOcrService : IOcrService
{
    public OcrVehicleResult? Answer { get; set; }
    public bool Unavailable { get; set; }

    /// <summary>Returns the configured OCR answer.</summary>
    /// <param name="imageBytes">The uploaded image.</param>
    /// <param name="fileName">The uploaded file name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The configured result.</returns>
    public Task<OcrVehicleResult?> ExtractCertificateAsync(byte[] imageBytes, string fileName, CancellationToken ct = default)
    {
        if (Unavailable) throw new OcrServiceUnavailableException();
        return Task.FromResult(Answer);
    }

    /// <summary>Clears the configured response.</summary>
    public void Reset() { Answer = null; Unavailable = false; }
}
