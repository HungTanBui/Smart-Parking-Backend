using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowMultipleUnassignedActiveSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_Active_Lot_Slot",
                table: "ParkingSessions");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_Active_Lot_Slot",
                table: "ParkingSessions",
                columns: new[] { "ParkingLotId", "SlotCode" },
                unique: true,
                filter: "[Status] = 'Active' AND [SlotCode] <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_Active_Lot_Slot",
                table: "ParkingSessions");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_Active_Lot_Slot",
                table: "ParkingSessions",
                columns: new[] { "ParkingLotId", "SlotCode" },
                unique: true,
                filter: "[Status] = 'Active'");
        }
    }
}
