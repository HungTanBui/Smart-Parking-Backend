using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveOccupancySurcharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OccupancySurgeActive",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "OccupancyMultiplier",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "OccupancyThresholdPercent",
                table: "LotPricingPolicies");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OccupancySurgeActive",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "OccupancyMultiplier",
                table: "LotPricingPolicies",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                // Rolling back restores the former default surcharge settings, not a zero multiplier.
                defaultValue: 1.3m);

            migrationBuilder.AddColumn<int>(
                name: "OccupancyThresholdPercent",
                table: "LotPricingPolicies",
                type: "int",
                nullable: false,
                defaultValue: 85);
        }
    }
}
