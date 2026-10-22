using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Common.Interfaces.Services;

/// <summary>
/// Ước tính quãng đường và thời gian di chuyển (ETA) giữa hai tọa độ.
/// Không phụ thuộc nhà cung cấp bản đồ cụ thể (Google Maps, Goong, OSRM...) —
/// việc chọn provider nằm ở tầng Infrastructure.
/// </summary>
public interface ITravelEstimateService
{
    Task<TravelEstimateDto> GetTravelEstimateAsync(
        double originLat,
        double originLng,
        double destLat,
        double destLng,
        string mode = "driving",
        CancellationToken cancellationToken = default);
}
