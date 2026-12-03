using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationBookingType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "BookingType",
                table: "Reservations",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BookingType",
                table: "Reservations");
        }
    }
}
