using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

/// <summary>
/// The SPACEIN default parking policy (version 1), seeded by the AddParkingPolicies migration. Every lot without a
/// published policy of its own uses it. Changing this text needs a new migration, because customers' acceptances
/// point at the seeded row and its content hash.
/// </summary>
public static class DefaultParkingPolicySeed
{
    /// <summary>Fixed id so the migration and the tests always refer to the same row.</summary>
    public static readonly Guid Id = Guid.Parse("7d4f2b1e-3c8a-4e6f-9b5d-1a2c3e4f5a60");

    public const string Title = "Quy định bãi đỗ xe & Chính sách SPACEIN";

    /// <summary>Fixed creation / publication time of the seeded row (UTC).</summary>
    public static readonly DateTime PublishedAtUtc = new(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc);

    public static readonly IReadOnlyList<PolicyClause> Clauses =
    [
        new("Tốc độ di chuyển & Đèn khẩn cấp",
            "Di chuyển **dưới 5 km/h** trong khuôn viên bãi đỗ xe và luôn bật **đèn cảnh báo nguy hiểm (hazard)** khi di chuyển tìm ô hoặc chuẩn bị lùi đỗ."),
        new("Khu vực đỗ xe & Phân bổ tự động",
            "Đỗ xe đúng tại **khu vực được chỉ định**. Vị trí ô đỗ cụ thể được hệ thống camera AI **tự động phân bổ tại barrier** khi xe check-in vào bãi."),
        new("An toàn phòng cháy chữa cháy & Hàng cấm",
            "**Nghiêm cấm tuyệt đối** mang theo chất dễ cháy nổ, vũ khí, hóa chất nguy hiểm hoặc hàng cấm trong xe khi gửi tại bãi."),
        new("Thời gian giữ chỗ & Quy tắc hủy tự động",
            "Cho phép check-in sớm tối đa **15 phút**. Đơn đặt chỗ được bảo lưu tối đa **30 phút** kể từ giờ hẹn; quá thời gian này, hệ thống sẽ **tự động hủy và KHÔNG hoàn tiền**."),
        new("Phụ phí phạt quá giờ",
            "Phương tiện đỗ quá khung giờ đã đặt trước sẽ bị tính **phí phạt quá giờ (gấp 2 lần giá giờ gốc)** tính theo block 60 phút và thanh toán tại barrier cổng ra."),
        new("Chính sách hủy đơn & Hoàn tiền",
            "Áp dụng cho cả đặt chỗ theo giờ và vé tháng. Hủy trước giờ bắt đầu **hơn 60 phút** sẽ được **hoàn 100% tiền** vào ví SPACEIN (thanh toán tiền mặt hoàn tại quầy). Hủy trong khoảng **15 đến 60 phút** trước giờ bắt đầu vẫn được hủy nhưng **không hoàn tiền (0%)**. **Không thể hủy** trong vòng **15 phút** trước giờ bắt đầu, sau giờ bắt đầu hoặc sau khi xe đã vào bãi."),
        new("Tính năng Khóa xe thông minh (Lock Vehicle)",
            "Để bảo vệ an toàn tối đa, bạn có thể bật tính năng **'Khóa xe' (Lock Vehicle)** trên app sau khi đỗ. Barrier cổng xuất sẽ **khóa giữ xe** cho đến khi bạn mở khóa trên ứng dụng."),
        new("Quy định chống spam đặt giữ chỗ",
            "Nếu tài khoản hủy đơn đặt chỗ (chưa thanh toán) **quá 3 lần trong một ngày**, hệ thống sẽ kích hoạt cảnh báo vi phạm và **khóa tính năng đặt chỗ trong 24 giờ**.")
    ];
}
