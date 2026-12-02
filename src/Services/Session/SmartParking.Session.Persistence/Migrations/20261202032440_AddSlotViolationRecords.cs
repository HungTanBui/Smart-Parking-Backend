using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSlotViolationRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SlotViolationRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LicensePlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NormalizedPlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OriginalSlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalSlotCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    MisplacedSlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MisplacedSlotCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TargetPenaltySlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetPenaltySlotCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReportedByStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportedByStaffName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ReportedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RelocatedByStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RelocatedByStaffName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    RelocatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlotViolationRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SlotViolationRecords_ParkingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "ParkingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SlotViolationRecords_ParkingLotId_Status_ReportedAtUtc",
                table: "SlotViolationRecords",
                columns: new[] { "ParkingLotId", "Status", "ReportedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SlotViolationRecords_SessionId",
                table: "SlotViolationRecords",
                column: "SessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SlotViolationRecords");
        }
    }
}
