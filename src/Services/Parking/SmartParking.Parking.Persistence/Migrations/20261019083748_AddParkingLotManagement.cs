using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddParkingLotManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing lots (the seeded 3D lot) become active, open 24h, car-only, 1000 m search radius
            migrationBuilder.AddColumn<int>(
                name: "Amenities",
                table: "ParkingLots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "CloseTime",
                table: "ParkingLots",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactPhone",
                table: "ParkingLots",
                type: "varchar(15)",
                unicode: false,
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                table: "ParkingLots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "ParkingLots",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EntranceLatitude",
                table: "ParkingLots",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EntranceLongitude",
                table: "ParkingLots",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HeightLimitMeters",
                table: "ParkingLots",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Is24Hours",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCovered",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "Latitude",
                table: "ParkingLots",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Longitude",
                table: "ParkingLots",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "OpenTime",
                table: "ParkingLots",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SearchRadiusMeters",
                table: "ParkingLots",
                type: "int",
                nullable: false,
                defaultValue: 1000);

            migrationBuilder.AddColumn<byte>(
                name: "Status",
                table: "ParkingLots",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                table: "ParkingLots",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupportedVehicleTypes",
                table: "ParkingLots",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "ParkingLots",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedBy",
                table: "ParkingLots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingLots_IsActive_Status",
                table: "ParkingLots",
                columns: new[] { "IsActive", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingLots_IsActive_Status",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Amenities",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "CloseTime",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "ContactPhone",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "EntranceLatitude",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "EntranceLongitude",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "HeightLimitMeters",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Is24Hours",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "IsCovered",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "OpenTime",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "SearchRadiusMeters",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "SupportedVehicleTypes",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                table: "ParkingLots");
        }
    }
}
