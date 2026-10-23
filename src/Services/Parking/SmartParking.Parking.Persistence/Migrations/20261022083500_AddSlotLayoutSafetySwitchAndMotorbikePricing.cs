using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSlotLayoutSafetySwitchAndMotorbikePricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "PendingStatus",
                table: "ParkingSlots",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Row",
                table: "ParkingSlots",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Col",
                table: "ParkingSlots",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Orientation",
                table: "ParkingSlots",
                type: "nvarchar(15)",
                maxLength: 15,
                nullable: true,
                defaultValue: "vertical");

            migrationBuilder.AddColumn<float>(
                name: "Width",
                table: "ParkingSlots",
                type: "real",
                nullable: false,
                defaultValue: 2.5f);

            migrationBuilder.AddColumn<float>(
                name: "Height",
                table: "ParkingSlots",
                type: "real",
                nullable: false,
                defaultValue: 5.0f);

            migrationBuilder.AddColumn<long>(
                name: "HourlyMotorbikePrice",
                table: "LotPricingPolicies",
                type: "bigint",
                nullable: false,
                defaultValue: 5000L);

            migrationBuilder.AddColumn<long>(
                name: "OvernightMotorbikeFee",
                table: "LotPricingPolicies",
                type: "bigint",
                nullable: false,
                defaultValue: 25000L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PendingStatus",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "Row",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "Col",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "Orientation",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "Width",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "Height",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "HourlyMotorbikePrice",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "OvernightMotorbikeFee",
                table: "LotPricingPolicies");
        }
    }
}
