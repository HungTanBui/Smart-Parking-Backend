using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LotPayScaleAndDaysOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PublicHolidays_Date",
                table: "PublicHolidays");

            migrationBuilder.DropIndex(
                name: "IX_PayGrades_Code",
                table: "PayGrades");

            migrationBuilder.AddColumn<Guid>(
                name: "ParkingLotId",
                table: "PublicHolidays",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ParkingLotId",
                table: "PayGrades",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "LotPayrollSettings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedBy",
                table: "LotPayrollSettings",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PublicHolidays_ParkingLotId_Date",
                table: "PublicHolidays",
                columns: new[] { "ParkingLotId", "Date" },
                unique: true,
                filter: "[ParkingLotId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayGrades_ParkingLotId_Code",
                table: "PayGrades",
                columns: new[] { "ParkingLotId", "Code" },
                unique: true,
                filter: "[ParkingLotId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PublicHolidays_ParkingLotId_Date",
                table: "PublicHolidays");

            migrationBuilder.DropIndex(
                name: "IX_PayGrades_ParkingLotId_Code",
                table: "PayGrades");

            migrationBuilder.DropColumn(
                name: "ParkingLotId",
                table: "PublicHolidays");

            migrationBuilder.DropColumn(
                name: "ParkingLotId",
                table: "PayGrades");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "LotPayrollSettings");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                table: "LotPayrollSettings");

            migrationBuilder.CreateIndex(
                name: "IX_PublicHolidays_Date",
                table: "PublicHolidays",
                column: "Date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayGrades_Code",
                table: "PayGrades",
                column: "Code",
                unique: true);
        }
    }
}
