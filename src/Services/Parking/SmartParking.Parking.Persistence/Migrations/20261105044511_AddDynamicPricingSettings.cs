using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicPricingSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing tariff versions get the SRS 3.5.2 defaults: peak 07:00-09:00 and 17:00-19:00 Monday to Friday
            // at x1.2, more than 85% full at x1.3 (US-6.2)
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
                defaultValue: 1.3m);

            migrationBuilder.AddColumn<int>(
                name: "OccupancyThresholdPercent",
                table: "LotPricingPolicies",
                type: "int",
                nullable: false,
                defaultValue: 85);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "PeakEnd",
                table: "LotPricingPolicies",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(9, 0, 0));

            migrationBuilder.AddColumn<decimal>(
                name: "PeakMultiplier",
                table: "LotPricingPolicies",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 1.2m);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "PeakStart",
                table: "LotPricingPolicies",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(7, 0, 0));

            migrationBuilder.AddColumn<bool>(
                name: "PeakWeekdaysOnly",
                table: "LotPricingPolicies",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "SecondPeakEnd",
                table: "LotPricingPolicies",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "SecondPeakStart",
                table: "LotPricingPolicies",
                type: "time",
                nullable: true);

            migrationBuilder.Sql("UPDATE LotPricingPolicies SET SecondPeakStart = '17:00', SecondPeakEnd = '19:00'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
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

            migrationBuilder.DropColumn(
                name: "PeakEnd",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "PeakMultiplier",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "PeakStart",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "PeakWeekdaysOnly",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "SecondPeakEnd",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "SecondPeakStart",
                table: "LotPricingPolicies");
        }
    }
}
