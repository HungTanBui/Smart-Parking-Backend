using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNormalizedPlateNumberToReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedPlateNumber",
                table: "Reservations",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                computedColumnSql: "REPLACE(REPLACE(REPLACE(UPPER([PlateNumber]), '-', ''), '.', ''), ' ', '')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_NormalizedPlateNumber_Status",
                table: "Reservations",
                columns: new[] { "NormalizedPlateNumber", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ParkingLotId_NormalizedPlateNumber_Status",
                table: "Reservations",
                columns: new[] { "ParkingLotId", "NormalizedPlateNumber", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reservations_NormalizedPlateNumber_Status",
                table: "Reservations");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_ParkingLotId_NormalizedPlateNumber_Status",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "NormalizedPlateNumber",
                table: "Reservations");
        }
    }
}
