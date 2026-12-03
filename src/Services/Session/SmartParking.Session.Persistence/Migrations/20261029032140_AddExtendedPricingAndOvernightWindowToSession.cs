using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExtendedPricingAndOvernightWindowToSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExtendedBlockMinutes",
                table: "ParkingSessions",
                type: "int",
                nullable: false,
                defaultValue: 720);

            migrationBuilder.AddColumn<long>(
                name: "ExtendedBlockPriceVnd",
                table: "ParkingSessions",
                type: "bigint",
                nullable: false,
                defaultValue: 75000L);

            migrationBuilder.AddColumn<string>(
                name: "OvernightEnd",
                table: "ParkingSessions",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "06:00");

            migrationBuilder.AddColumn<string>(
                name: "OvernightStart",
                table: "ParkingSessions",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "22:00");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtendedBlockMinutes",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "ExtendedBlockPriceVnd",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "OvernightEnd",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "OvernightStart",
                table: "ParkingSessions");
        }
    }
}
