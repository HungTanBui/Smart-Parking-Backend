using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Interfaces.Services;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

/// <summary>
/// Xử lý truy vấn ước tính thời gian và quãng đường di chuyển từ vị trí người dùng đến một bãi đỗ xe cụ thể (US-3.3).
/// </summary>
public class GetParkingLotEtaQueryHandler : IRequestHandler<GetParkingLotEtaQuery, ParkingLotEtaResponseDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly ITravelEstimateService _travelEstimateService;
    private readonly ILogger<GetParkingLotEtaQueryHandler> _logger;

    public GetParkingLotEtaQueryHandler(
        IParkingLotRepository lotRepository,
        ITravelEstimateService travelEstimateService,
        ILogger<GetParkingLotEtaQueryHandler> logger)
    {
        _lotRepository = lotRepository;
        _travelEstimateService = travelEstimateService;
        _logger = logger;
    }

    /// <summary>
    /// Thực thi tính toán ETA đến bãi đỗ xe.
    /// Kiểm tra tính hợp lệ về tọa độ của bãi xe và gọi <see cref="ITravelEstimateService"/> để lấy dữ liệu di chuyển.
    /// </summary>
    public async Task<ParkingLotEtaResponseDto> Handle(GetParkingLotEtaQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetByIdAsync(request.ParkingLotId, cancellationToken);
        if (lot == null)
        {
            _logger.LogWarning("Không tìm thấy bãi đỗ xe với Id: {ParkingLotId}", request.ParkingLotId);
            throw new NotFoundException("NOT_FOUND", "ParkingLotId", $"Không tìm thấy thông tin bãi đỗ xe với Id: {request.ParkingLotId}");
        }

        // Không tự đoán tọa độ: trả ETA tới sai địa điểm còn tệ hơn báo lỗi rõ ràng.
        // Tọa độ là decimal bắt buộc (Sprint3); (0, 0) = giá trị mặc định của cột trên DB cũ, tức là chưa cấu hình.
        if (lot.Latitude == 0m && lot.Longitude == 0m)
        {
            _logger.LogWarning("Bãi đỗ xe {ParkingLotId} chưa được cấu hình tọa độ, không thể tính ETA.", lot.Id);
            throw new BusinessRuleException(
                "PARKING_LOT_COORDINATES_MISSING",
                "ParkingLotId",
                $"Bãi đỗ xe '{lot.Name}' chưa được cấu hình tọa độ nên chưa thể tính thời gian di chuyển.");
        }

        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "driving" : request.Mode.Trim().ToLowerInvariant();

        var estimate = await _travelEstimateService.GetTravelEstimateAsync(
            request.OriginLatitude,
            request.OriginLongitude,
            (double)lot.Latitude,
            (double)lot.Longitude,
            mode,
            cancellationToken);

        return new ParkingLotEtaResponseDto
        {
            ParkingLotId = lot.Id,
            ParkingLotName = lot.Name,
            DestinationAddress = string.IsNullOrWhiteSpace(estimate.DestinationAddress) ? lot.Address : estimate.DestinationAddress,
            OriginAddress = estimate.OriginAddress,
            OriginCoordinates = estimate.OriginCoordinates,
            DestinationCoordinates = estimate.DestinationCoordinates ?? new CoordinatesDto((double)lot.Latitude, (double)lot.Longitude),
            Distance = estimate.Distance,
            Duration = estimate.Duration,
            DurationInTraffic = estimate.DurationInTraffic,
            TravelMode = estimate.TravelMode,
            Status = estimate.Status,
            IsFallback = estimate.IsFallback,
            CalculatedAt = estimate.CalculatedAt
        };
    }
}
