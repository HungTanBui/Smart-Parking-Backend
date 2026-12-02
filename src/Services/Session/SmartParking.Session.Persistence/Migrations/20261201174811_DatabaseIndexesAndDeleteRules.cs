using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIndexesAndDeleteRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_OwnerUserId_Status_EntryTimeUtc",
                table: "ParkingSessions",
                columns: new[] { "OwnerUserId", "Status", "EntryTimeUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ParkingSessions_Status_ExitTimeUtc_Id",
                table: "ParkingSessions",
                columns: new[] { "Status", "ExitTimeUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_OwnerUserId_Status_EntryTimeUtc",
                table: "ParkingSessions");

            migrationBuilder.DropIndex(
                name: "IX_ParkingSessions_Status_ExitTimeUtc_Id",
                table: "ParkingSessions");
        }
    }
}
