using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// Repository quản lý truy xuất và cập nhật dữ liệu các ô đỗ xe (<see cref="ParkingSlot"/>).
/// </summary>
public interface IParkingSlotRepository
{
    /// <summary>Lấy thông tin chi tiết của một ô đỗ theo Id kèm tầng và khu vực.</summary>
    Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tìm ô đỗ xe dựa theo mã vị trí duy nhất (SlotCode, ví dụ: "F0-Z1-01").</summary>
    Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách các ô đỗ xe theo định danh tầng (FloorId).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorAsync(Guid floorId, CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách các ô đỗ xe theo số thứ tự tầng (FloorNumber).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default);

    /// <summary>Lấy toàn bộ danh sách ô đỗ xe trong hệ thống kèm thông tin tầng và khu vực.</summary>
    Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách ô đỗ xe thuộc về một bãi đỗ xe cụ thể (ParkingLotId).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>Đếm số lượng ô đỗ theo trạng thái cụ thể trong một bãi đỗ xe.</summary>
    Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default);

    /// <summary>Cập nhật thông tin thực thể ô đỗ xe vào DbContext.</summary>
    Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm mới một ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm hàng loạt ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default);
}
