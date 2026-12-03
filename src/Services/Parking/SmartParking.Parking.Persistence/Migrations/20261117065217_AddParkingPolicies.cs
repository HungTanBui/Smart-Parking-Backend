using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParkingPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ParkingPolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ClausesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ContentHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParkingPolicyVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParkingPolicyVersions_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ParkingPolicyAcceptances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ContentHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParkingPolicyAcceptances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParkingPolicyAcceptances_ParkingPolicyVersions_PolicyVersionId",
                        column: x => x.PolicyVersionId,
                        principalTable: "ParkingPolicyVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ParkingPolicyVersions",
                columns: new[] { "Id", "ClausesJson", "ContentHash", "CreatedAtUtc", "ParkingLotId", "PublishedAtUtc", "PublishedBy", "Status", "Title", "UpdatedAtUtc", "VersionNumber" },
                values: new object[] { new Guid("7d4f2b1e-3c8a-4e6f-9b5d-1a2c3e4f5a60"), "[{\"title\":\"Tốc độ di chuyển & Đèn khẩn cấp\",\"body\":\"Di chuyển **dưới 5 km/h** trong khuôn viên bãi đỗ xe và luôn bật **đèn cảnh báo nguy hiểm (hazard)** khi di chuyển tìm ô hoặc chuẩn bị lùi đỗ.\"},{\"title\":\"Khu vực đỗ xe & Phân bổ tự động\",\"body\":\"Đỗ xe đúng tại **khu vực được chỉ định**. Vị trí ô đỗ cụ thể được hệ thống camera AI **tự động phân bổ tại barrier** khi xe check-in vào bãi.\"},{\"title\":\"An toàn phòng cháy chữa cháy & Hàng cấm\",\"body\":\"**Nghiêm cấm tuyệt đối** mang theo chất dễ cháy nổ, vũ khí, hóa chất nguy hiểm hoặc hàng cấm trong xe khi gửi tại bãi.\"},{\"title\":\"Thời gian giữ chỗ & Quy tắc hủy tự động\",\"body\":\"Cho phép check-in sớm tối đa **15 phút**. Đơn đặt chỗ được bảo lưu tối đa **30 phút** kể từ giờ hẹn; quá thời gian này, hệ thống sẽ **tự động hủy và KHÔNG hoàn tiền**.\"},{\"title\":\"Phụ phí phạt quá giờ\",\"body\":\"Phương tiện đỗ quá khung giờ đã đặt trước sẽ bị tính **phí phạt quá giờ (gấp 2 lần giá giờ gốc)** tính theo block 60 phút và thanh toán tại barrier cổng ra.\"},{\"title\":\"Chính sách hủy đơn & Hoàn tiền vào ví\",\"body\":\"Hủy đặt chỗ trước giờ hẹn **tối thiểu 60 phút** sẽ được **hoàn 100% tiền** vào ví. **Không thể hủy** sau khi xe đã vào bãi hoặc trong vòng 1 giờ trước giờ bắt đầu.\"},{\"title\":\"Tính năng Khóa xe thông minh (Lock Vehicle)\",\"body\":\"Để bảo vệ an toàn tối đa, bạn có thể bật tính năng **'Khóa xe' (Lock Vehicle)** trên app sau khi đỗ. Barrier cổng xuất sẽ **khóa giữ xe** cho đến khi bạn mở khóa trên ứng dụng.\"},{\"title\":\"Quy định chống spam đặt giữ chỗ\",\"body\":\"Nếu tài khoản hủy đơn đặt chỗ (chưa thanh toán) **quá 3 lần trong một ngày**, hệ thống sẽ kích hoạt cảnh báo vi phạm và **khóa tính năng đặt chỗ trong 24 giờ**.\"}]", "b0e4486ff8a9140a928c65f6bebcf43594e666a8e3a866f494993457a7871efa", new DateTime(2026, 11, 17, 0, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 11, 17, 0, 0, 0, 0, DateTimeKind.Utc), null, (byte)2, "Quy định bãi đỗ xe & Chính sách SPACEIN", new DateTime(2026, 11, 17, 0, 0, 0, 0, DateTimeKind.Utc), 1 });

            migrationBuilder.CreateIndex(
                name: "IX_ParkingPolicyAcceptances_PolicyVersionId",
                table: "ParkingPolicyAcceptances",
                column: "PolicyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingPolicyAcceptances_UserId_PolicyVersionId",
                table: "ParkingPolicyAcceptances",
                columns: new[] { "UserId", "PolicyVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingPolicyVersions_ParkingLotId_Status_Current",
                table: "ParkingPolicyVersions",
                columns: new[] { "ParkingLotId", "Status" },
                unique: true,
                filter: "[Status] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingPolicyVersions_ParkingLotId_VersionNumber",
                table: "ParkingPolicyVersions",
                columns: new[] { "ParkingLotId", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParkingPolicyAcceptances");

            migrationBuilder.DropTable(
                name: "ParkingPolicyVersions");
        }
    }
}
