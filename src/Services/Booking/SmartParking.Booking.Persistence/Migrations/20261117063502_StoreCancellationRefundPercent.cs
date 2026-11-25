using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StoreCancellationRefundPercent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CancellationRefundPercent",
                table: "Reservations",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancellationRefundPercent",
                table: "Reservations");
        }
    }
}
