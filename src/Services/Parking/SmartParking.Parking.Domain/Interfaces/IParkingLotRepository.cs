using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// Repository quản lý truy xuất và thao tác dữ liệu thực thể bãi đỗ xe (<see cref="ParkingLot"/>).
/// </summary>
public interface IParkingLotRepository
{
    /// <summary>Lấy thông tin bãi đỗ xe theo Id kèm danh sách tầng và khu vực.</summary>
    Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Lấy thông tin bãi đỗ xe theo mã định danh duy nhất (Code).</summary>
    Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách tất cả các bãi đỗ xe trong hệ thống.</summary>
    Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Lấy toàn bộ chi tiết cơ sở hạ tầng (tầng, khu vực, danh sách ô đỗ) của bãi xe.</summary>
    Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Thêm một bãi đỗ xe mới vào cơ sở dữ liệu.</summary>
    Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default);
}
