using MediatR;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

/// <summary>
/// Xử lý truy vấn tính toán ma trận khoảng cách và thời gian di chuyển (ETA) giữa hai tọa độ địa lý bất kỳ (US-3.3).
/// </summary>
public class CalculateEtaQueryHandler : IRequestHandler<CalculateEtaQuery, TravelEstimateDto>
{
    private readonly ITravelEstimateService _travelEstimateService;

    public CalculateEtaQueryHandler(ITravelEstimateService travelEstimateService)
    {
        _travelEstimateService = travelEstimateService;
    }

    /// <summary>
    /// Thực thi tính toán ETA giữa hai cặp tọa độ thông qua <see cref="ITravelEstimateService"/>.
    /// </summary>
    public async Task<TravelEstimateDto> Handle(CalculateEtaQuery request, CancellationToken cancellationToken)
    {
        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "driving" : request.Mode.Trim().ToLowerInvariant();

        return await _travelEstimateService.GetTravelEstimateAsync(
            request.OriginLatitude,
            request.OriginLongitude,
            request.DestinationLatitude,
            request.DestinationLongitude,
            mode,
            cancellationToken);
    }
}
