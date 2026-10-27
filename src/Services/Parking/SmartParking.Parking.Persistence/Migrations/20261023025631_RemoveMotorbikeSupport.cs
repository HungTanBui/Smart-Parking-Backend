using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <summary>
    /// The system only supports cars (OR-LOT-10): motorbike slots become Standard (SlotType 5 → 0), lots accept
    /// cars only (SupportedVehicleTypes → Car = 1), and the motorbike tariff columns are dropped.
    /// </summary>
    public partial class RemoveMotorbikeSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [ParkingSlots] SET [SlotType] = 0 WHERE [SlotType] = 5;");
            migrationBuilder.Sql("UPDATE [ParkingLots] SET [SupportedVehicleTypes] = 1 WHERE [SupportedVehicleTypes] <> 1;");

            migrationBuilder.DropColumn(
                name: "HourlyMotorbikePrice",
                table: "LotPricingPolicies");

            migrationBuilder.DropColumn(
                name: "OvernightMotorbikeFee",
                table: "LotPricingPolicies");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
    }
}
