using SmartParking.Vehicle.Application.Common.Images;

namespace SmartParking.Vehicle.Application.Interfaces;

public record VehicleImageContent(byte[] Content, string ContentType);

/// <summary>
/// Private storage for vehicle images. Images are never publicly reachable;
/// they are only served through the API after an access check.
/// </summary>
public interface IVehicleImageStorage
{
    /// <summary>False when storage settings are missing; image endpoints then return 503.</summary>
    bool IsConfigured { get; }

    /// <summary>Uploads an already validated image and returns its object path in storage.</summary>
    Task<string> UploadAsync(Guid vehicleId, byte[] content, ImageFormat format, CancellationToken cancellationToken = default);

    /// <summary>Downloads an image, or returns null when it no longer exists in storage.</summary>
    Task<VehicleImageContent?> DownloadAsync(string objectPath, CancellationToken cancellationToken = default);

    /// <summary>Best-effort delete: failures are logged as warnings and never thrown.</summary>
    Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default);
}
