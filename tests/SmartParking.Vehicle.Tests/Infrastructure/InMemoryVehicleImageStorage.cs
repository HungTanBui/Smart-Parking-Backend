using System.Collections.Concurrent;
using SmartParking.Vehicle.Application.Common.Images;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Tests.Infrastructure;

/// <summary>In-memory replacement for Supabase Storage (tests never call the real service).</summary>
public class InMemoryVehicleImageStorage : IVehicleImageStorage
{
    private readonly ConcurrentDictionary<string, VehicleImageContent> _images = new();

    public bool IsConfigured { get; set; } = true;

    public int Count => _images.Count;

    public bool Contains(string objectPath) => _images.ContainsKey(objectPath);

    /// <summary>Simulates an image deleted directly on the storage side.</summary>
    public void RemoveOutOfBand(string objectPath) => _images.TryRemove(objectPath, out _);

    public Task<string> UploadAsync(Guid vehicleId, byte[] content, ImageFormat format, CancellationToken cancellationToken = default)
    {
        var path = $"vehicles/{vehicleId:N}/{Guid.NewGuid():N}.{ImageFormatDetector.ToExtension(format)}";
        _images[path] = new VehicleImageContent(content, ImageFormatDetector.ToContentType(format));
        return Task.FromResult(path);
    }

    public Task<VehicleImageContent?> DownloadAsync(string objectPath, CancellationToken cancellationToken = default) =>
        Task.FromResult(_images.TryGetValue(objectPath, out var image) ? image : null);

    public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        _images.TryRemove(objectPath, out _);
        return Task.CompletedTask;
    }
}
