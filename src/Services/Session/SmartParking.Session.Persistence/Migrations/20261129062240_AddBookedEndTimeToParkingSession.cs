using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookedEndTimeToParkingSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BookedEndTimeUtc",
                table: "ParkingSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_Status_BookedEndTimeUtc",
                table: "ParkingSessions",
                columns: new[] { "Status", "BookedEndTimeUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_Status_BookedEndTimeUtc",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "BookedEndTimeUtc",
                table: "ParkingSessions");
        }
    }
}
