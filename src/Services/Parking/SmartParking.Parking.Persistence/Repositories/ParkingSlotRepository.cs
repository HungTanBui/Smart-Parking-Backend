using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Triển khai truy xuất và cập nhật dữ liệu các ô đỗ xe qua Entity Framework Core.
/// </summary>
public class ParkingSlotRepository : IParkingSlotRepository
{
    private readonly ParkingDbContext _context;

    public ParkingSlotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>Lấy thông tin chi tiết của một ô đỗ theo Id kèm tầng và khu vực.</summary>
    public async Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Tìm ô đỗ xe dựa theo mã vị trí duy nhất (SlotCode, ví dụ: "F0-Z1-01").</summary>
    public async Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default)
    {
        var normalized = slotCode.Trim().ToUpperInvariant();
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.SlotCode == normalized, cancellationToken);
    }

    /// <summary>Lấy danh sách các ô đỗ xe theo định danh tầng (FloorId).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByFloorAsync(Guid floorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.FloorId == floorId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy danh sách các ô đỗ xe theo số thứ tự tầng (FloorNumber).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.Floor != null && x.Floor.FloorNumber == floorNumber)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy toàn bộ danh sách ô đỗ xe trong hệ thống kèm thông tin tầng và khu vực.</summary>
    public async Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy danh sách ô đỗ xe thuộc về một bãi đỗ xe cụ thể (ParkingLotId).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Đếm số lượng ô đỗ theo trạng thái cụ thể trong một bãi đỗ xe.</summary>
    public async Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .CountAsync(x => x.ParkingLotId == lotId && x.Status == status, cancellationToken);
    }

    /// <summary>Cập nhật thông tin thực thể ô đỗ xe vào DbContext.</summary>
    public Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        _context.ParkingSlots.Update(slot);
        return Task.CompletedTask;
    }

    /// <summary>Thêm mới một ô đỗ xe vào cơ sở dữ liệu.</summary>
    public async Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddAsync(slot, cancellationToken);
    }

    /// <summary>Thêm hàng loạt ô đỗ xe vào cơ sở dữ liệu.</summary>
    public async Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddRangeAsync(slots, cancellationToken);
    }
}
