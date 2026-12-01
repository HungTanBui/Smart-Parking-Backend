using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIndexesAndDeleteRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ColleagueId_CreatedAt_Id",
                table: "ShiftSwapRequests",
                columns: new[] { "ColleagueId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ParkingLotId_CreatedAt_Id",
                table: "ShiftSwapRequests",
                columns: new[] { "ParkingLotId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_RequesterId_CreatedAt_Id",
                table: "ShiftSwapRequests",
                columns: new[] { "RequesterId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_ParkingLotId_CreatedAt_Id",
                table: "OvertimeRequests",
                columns: new[] { "ParkingLotId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_StaffUserId_CreatedAt_Id",
                table: "OvertimeRequests",
                columns: new[] { "StaffUserId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_ParkingLotId_CreatedAt_Id",
                table: "LeaveRequests",
                columns: new[] { "ParkingLotId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_StaffUserId_CreatedAt_Id",
                table: "LeaveRequests",
                columns: new[] { "StaffUserId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceChangeLogs_ShiftAssignmentId_ChangedAt_Id",
                table: "AttendanceChangeLogs",
                columns: new[] { "ShiftAssignmentId", "ChangedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShiftSwapRequests_ColleagueId_CreatedAt_Id",
                table: "ShiftSwapRequests");

            migrationBuilder.DropIndex(
                name: "IX_ShiftSwapRequests_ParkingLotId_CreatedAt_Id",
                table: "ShiftSwapRequests");

            migrationBuilder.DropIndex(
                name: "IX_ShiftSwapRequests_RequesterId_CreatedAt_Id",
                table: "ShiftSwapRequests");

            migrationBuilder.DropIndex(
                name: "IX_OvertimeRequests_ParkingLotId_CreatedAt_Id",
                table: "OvertimeRequests");

            migrationBuilder.DropIndex(
                name: "IX_OvertimeRequests_StaffUserId_CreatedAt_Id",
                table: "OvertimeRequests");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_ParkingLotId_CreatedAt_Id",
                table: "LeaveRequests");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_StaffUserId_CreatedAt_Id",
                table: "LeaveRequests");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceChangeLogs_ShiftAssignmentId_ChangedAt_Id",
                table: "AttendanceChangeLogs");
        }
    }
}
