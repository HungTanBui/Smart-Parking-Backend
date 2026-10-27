using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSessionDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ParkingSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SlotCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RegisteredVehicleId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    VehicleType = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    BodyType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    EntryLicensePlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NormalizedEntryPlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EntryTimeUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EntryFullImagePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EntryCroppedPlatePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EntryConfidence = table.Column<double>(type: "float", nullable: false),
                    EntryAutoAccepted = table.Column<bool>(type: "bit", nullable: false),
                    CheckInStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExitLicensePlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    NormalizedExitPlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ExitTimeUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExitFullImagePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExitCroppedPlatePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExitConfidence = table.Column<double>(type: "float", nullable: true),
                    IsPlateMatched = table.Column<bool>(type: "bit", nullable: true),
                    CheckOutStaffId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GraceMinutes = table.Column<int>(type: "int", nullable: false),
                    RoundingMinutes = table.Column<int>(type: "int", nullable: false),
                    FirstBlockMinutes = table.Column<int>(type: "int", nullable: false),
                    FirstBlockPriceVnd = table.Column<long>(type: "bigint", nullable: false),
                    HourlyPriceVnd = table.Column<long>(type: "bigint", nullable: false),
                    OvernightFeeVnd = table.Column<long>(type: "bigint", nullable: false),
                    TotalDurationMinutes = table.Column<int>(type: "int", nullable: true),
                    TotalFeeVnd = table.Column<long>(type: "bigint", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParkingSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_Active_NormalizedEntryPlate",
                table: "ParkingSessions",
                column: "NormalizedEntryPlate",
                unique: true,
                filter: "[Status] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_ParkingLotId_Status",
                table: "ParkingSessions",
                columns: new[] { "ParkingLotId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_SessionCode",
                table: "ParkingSessions",
                column: "SessionCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_SlotCode_Status",
                table: "ParkingSessions",
                columns: new[] { "SlotCode", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParkingSessions");
        }
    }
}
