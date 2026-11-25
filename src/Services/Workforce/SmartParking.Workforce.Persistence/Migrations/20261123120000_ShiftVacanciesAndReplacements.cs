using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <summary>
    /// Adds ShiftVacancies and ShiftReplacementLogs tables for shift replacement audit logs and open vacancies.
    /// </summary>
    public partial class ShiftVacanciesAndReplacements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ShiftReplacementLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToStaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftReplacementLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShiftVacancies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FormerStaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    LeaveRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FilledAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftVacancies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftReplacementLogs_AssignmentId_ChangedAt",
                table: "ShiftReplacementLogs",
                columns: new[] { "AssignmentId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftReplacementLogs_ParkingLotId_ChangedAt",
                table: "ShiftReplacementLogs",
                columns: new[] { "ParkingLotId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftVacancies_ParkingLotId_Status_WorkDate",
                table: "ShiftVacancies",
                columns: new[] { "ParkingLotId", "Status", "WorkDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftReplacementLogs");

            migrationBuilder.DropTable(
                name: "ShiftVacancies");
        }
    }
}
