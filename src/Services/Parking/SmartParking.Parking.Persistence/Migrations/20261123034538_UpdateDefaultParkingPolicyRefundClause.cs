using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateDefaultParkingPolicyRefundClause : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "ParkingPolicyVersions",
                keyColumn: "Id",
                keyValue: new Guid("7d4f2b1e-3c8a-4e6f-9b5d-1a2c3e4f5a60"),
                columns: new[] { "ClausesJson", "ContentHash" },
                values: new object[] { "[{\"title\":\"Tốc độ di chuyển & Đèn khẩn cấp\",\"body\":\"Di chuyển **dưới 5 km/h** trong khuôn viên bãi đỗ xe và luôn bật **đèn cảnh báo nguy hiểm (hazard)** khi di chuyển tìm ô hoặc chuẩn bị lùi đỗ.\"},{\"title\":\"Khu vực đỗ xe & Phân bổ tự động\",\"body\":\"Đỗ xe đúng tại **khu vực được chỉ định**. Vị trí ô đỗ cụ thể được hệ thống camera AI **tự động phân bổ tại barrier** khi xe check-in vào bãi.\"},{\"title\":\"An toàn phòng cháy chữa cháy & Hàng cấm\",\"body\":\"**Nghiêm cấm tuyệt đối** mang theo chất dễ cháy nổ, vũ khí, hóa chất nguy hiểm hoặc hàng cấm trong xe khi gửi tại bãi.\"},{\"title\":\"Thời gian giữ chỗ & Quy tắc hủy tự động\",\"body\":\"Cho phép check-in sớm tối đa **15 phút**. Đơn đặt chỗ được bảo lưu tối đa **30 phút** kể từ giờ hẹn; quá thời gian này, hệ thống sẽ **tự động hủy và KHÔNG hoàn tiền**.\"},{\"title\":\"Phụ phí phạt quá giờ\",\"body\":\"Phương tiện đỗ quá khung giờ đã đặt trước sẽ bị tính **phí phạt quá giờ (gấp 2 lần giá giờ gốc)** tính theo block 60 phút và thanh toán tại barrier cổng ra.\"},{\"title\":\"Chính sách hủy đơn & Hoàn tiền\",\"body\":\"Áp dụng cho cả đặt chỗ theo giờ và vé tháng. Hủy trước giờ bắt đầu **hơn 60 phút** sẽ được **hoàn 100% tiền** vào ví SPACEIN (thanh toán tiền mặt hoàn tại quầy). Hủy trong khoảng **15 đến 60 phút** trước giờ bắt đầu vẫn được hủy nhưng **không hoàn tiền (0%)**. **Không thể hủy** trong vòng **15 phút** trước giờ bắt đầu, sau giờ bắt đầu hoặc sau khi xe đã vào bãi.\"},{\"title\":\"Tính năng Khóa xe thông minh (Lock Vehicle)\",\"body\":\"Để bảo vệ an toàn tối đa, bạn có thể bật tính năng **'Khóa xe' (Lock Vehicle)** trên app sau khi đỗ. Barrier cổng xuất sẽ **khóa giữ xe** cho đến khi bạn mở khóa trên ứng dụng.\"},{\"title\":\"Quy định chống spam đặt giữ chỗ\",\"body\":\"Nếu tài khoản hủy đơn đặt chỗ (chưa thanh toán) **quá 3 lần trong một ngày**, hệ thống sẽ kích hoạt cảnh báo vi phạm và **khóa tính năng đặt chỗ trong 24 giờ**.\"}]", "c90f9b4259c54f5d19ee6b480995a66dbf3d8483a139f05d1ad65b980b250ada" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "ParkingPolicyVersions",
                keyColumn: "Id",
                keyValue: new Guid("7d4f2b1e-3c8a-4e6f-9b5d-1a2c3e4f5a60"),
                columns: new[] { "ClausesJson", "ContentHash" },
                values: new object[] { "[{\"title\":\"Tốc độ di chuyển & Đèn khẩn cấp\",\"body\":\"Di chuyển **dưới 5 km/h** trong khuôn viên bãi đỗ xe và luôn bật **đèn cảnh báo nguy hiểm (hazard)** khi di chuyển tìm ô hoặc chuẩn bị lùi đỗ.\"},{\"title\":\"Khu vực đỗ xe & Phân bổ tự động\",\"body\":\"Đỗ xe đúng tại **khu vực được chỉ định**. Vị trí ô đỗ cụ thể được hệ thống camera AI **tự động phân bổ tại barrier** khi xe check-in vào bãi.\"},{\"title\":\"An toàn phòng cháy chữa cháy & Hàng cấm\",\"body\":\"**Nghiêm cấm tuyệt đối** mang theo chất dễ cháy nổ, vũ khí, hóa chất nguy hiểm hoặc hàng cấm trong xe khi gửi tại bãi.\"},{\"title\":\"Thời gian giữ chỗ & Quy tắc hủy tự động\",\"body\":\"Cho phép check-in sớm tối đa **15 phút**. Đơn đặt chỗ được bảo lưu tối đa **30 phút** kể từ giờ hẹn; quá thời gian này, hệ thống sẽ **tự động hủy và KHÔNG hoàn tiền**.\"},{\"title\":\"Phụ phí phạt quá giờ\",\"body\":\"Phương tiện đỗ quá khung giờ đã đặt trước sẽ bị tính **phí phạt quá giờ (gấp 2 lần giá giờ gốc)** tính theo block 60 phút và thanh toán tại barrier cổng ra.\"},{\"title\":\"Chính sách hủy đơn & Hoàn tiền vào ví\",\"body\":\"Hủy đặt chỗ trước giờ hẹn **tối thiểu 60 phút** sẽ được **hoàn 100% tiền** vào ví. **Không thể hủy** sau khi xe đã vào bãi hoặc trong vòng 1 giờ trước giờ bắt đầu.\"},{\"title\":\"Tính năng Khóa xe thông minh (Lock Vehicle)\",\"body\":\"Để bảo vệ an toàn tối đa, bạn có thể bật tính năng **'Khóa xe' (Lock Vehicle)** trên app sau khi đỗ. Barrier cổng xuất sẽ **khóa giữ xe** cho đến khi bạn mở khóa trên ứng dụng.\"},{\"title\":\"Quy định chống spam đặt giữ chỗ\",\"body\":\"Nếu tài khoản hủy đơn đặt chỗ (chưa thanh toán) **quá 3 lần trong một ngày**, hệ thống sẽ kích hoạt cảnh báo vi phạm và **khóa tính năng đặt chỗ trong 24 giờ**.\"}]", "b0e4486ff8a9140a928c65f6bebcf43594e666a8e3a866f494993457a7871efa" });
        }
    }
}
