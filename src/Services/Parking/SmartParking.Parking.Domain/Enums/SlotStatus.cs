namespace SmartParking.Parking.Domain.Enums;

public enum SlotStatus : byte
{
    Available = 0,    // Còn trống (--status-avail)
    Reserved = 1,     // Đã đặt trước (--status-res)
    Occupied = 2,     // Đã đỗ / Đang đỗ (--status-occ)
    Maintenance = 3,  // Đang bảo trì (--status-maint)
    Unavailable = 4   // Ngưng hoạt động / Tạm khóa (--status-unavail)
}
