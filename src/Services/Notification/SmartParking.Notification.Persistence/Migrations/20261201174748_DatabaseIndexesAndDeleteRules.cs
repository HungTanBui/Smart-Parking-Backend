using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Notification.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIndexesAndDeleteRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CreatedAt",
                table: "Notifications",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PendingEmail_CreatedAt",
                table: "Notifications",
                column: "CreatedAt",
                filter: "[EmailStatus] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PendingPush_CreatedAt",
                table: "Notifications",
                column: "CreatedAt",
                filter: "[PushStatus] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_CreatedAt_Id",
                table: "Notifications",
                columns: new[] { "UserId", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notifications_CreatedAt",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PendingEmail_CreatedAt",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PendingPush_CreatedAt",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_CreatedAt_Id",
                table: "Notifications");
        }
    }
}
