using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionPeakSurchargeSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "OccupancyMultiplier",
                table: "ParkingSessions",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PeakSurchargeVnd",
                table: "ParkingSessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PeakWindowsJson",
                table: "ParkingSessions",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OccupancyMultiplier",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "PeakSurchargeVnd",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "PeakWindowsJson",
                table: "ParkingSessions");
        }
    }
}
