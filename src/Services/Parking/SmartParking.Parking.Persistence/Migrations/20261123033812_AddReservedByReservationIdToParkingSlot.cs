using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReservedByReservationIdToParkingSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReservedByReservationId",
                table: "ParkingSlots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSlots_ReservedByReservationId",
                table: "ParkingSlots",
                column: "ReservedByReservationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSlots_ReservedByReservationId",
                table: "ParkingSlots");

            migrationBuilder.DropColumn(
                name: "ReservedByReservationId",
                table: "ParkingSlots");
        }
    }
}
