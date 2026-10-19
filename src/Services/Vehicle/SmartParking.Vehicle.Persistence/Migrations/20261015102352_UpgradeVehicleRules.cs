using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Vehicle.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpgradeVehicleRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vehicles_VehicleCode",
                table: "Vehicles");

            migrationBuilder.AddColumn<string>(
                name: "ImageObjectPath",
                table: "Vehicles",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_VehicleCode",
                table: "Vehicles",
                column: "VehicleCode",
                unique: true,
                filter: "[IsActive] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vehicles_VehicleCode",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "ImageObjectPath",
                table: "Vehicles");

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_VehicleCode",
                table: "Vehicles",
                column: "VehicleCode");
        }
    }
}
