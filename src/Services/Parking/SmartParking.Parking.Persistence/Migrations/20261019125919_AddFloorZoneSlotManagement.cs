using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFloorZoneSlotManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Soft delete: every existing floor, zone and slot (the seeded 3D lot) stays active (IsActive default 1)
            migrationBuilder.DropIndex(
                name: "IX_ParkingZones_ParkingLotId_ZoneCode",
                table: "ParkingZones");

            migrationBuilder.DropIndex(
                name: "IX_ParkingSlots_SlotCode",
                table: "ParkingSlots");

            migrationBuilder.DropIndex(
                name: "IX_ParkingFloors_ParkingLotId_FloorNumber",
                table: "ParkingFloors");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "ParkingZones",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "ParkingSlots",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                table: "ParkingSlots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "ParkingSlots",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "ParkingFloors",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingZones_ParkingLotId_ZoneCode",
                table: "ParkingZones",
                columns: new[] { "ParkingLotId", "ZoneCode" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSlots_ParkingLotId_SlotCode",
                table: "ParkingSlots",
                columns: new[] { "ParkingLotId", "SlotCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingFloors_ParkingLotId_FloorNumber",
                table: "ParkingFloors",
                columns: new[] { "ParkingLotId", "FloorNumber" },
                unique: true,
                filter: "[IsActive] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingZones_ParkingLotId_ZoneCode",
                table: "ParkingZones");

            migrationBuilder.DropIndex(
                name: "IX_ParkingSlots_ParkingLotId_SlotCode",
                table: "ParkingSlots");

            migrationBuilder.DropIndex(
                name: "IX_ParkingFloors_ParkingLotId_FloorNumber",
                table: "ParkingFloors");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "ParkingZones");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "ParkingFloors");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingZones_ParkingLotId_ZoneCode",
                table: "ParkingZones",
                columns: new[] { "ParkingLotId", "ZoneCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSlots_SlotCode",
                table: "ParkingSlots",
                column: "SlotCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingFloors_ParkingLotId_FloorNumber",
                table: "ParkingFloors",
                columns: new[] { "ParkingLotId", "FloorNumber" },
                unique: true);
        }
    }
}
