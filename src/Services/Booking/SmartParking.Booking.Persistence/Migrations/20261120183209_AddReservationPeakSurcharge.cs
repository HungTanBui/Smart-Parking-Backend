using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationPeakSurcharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PeakMinutes",
                table: "Reservations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PeakSurchargeVnd",
                table: "Reservations",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PeakMinutes",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "PeakSurchargeVnd",
                table: "Reservations");
        }
    }
}
