using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSameDatabaseForeignKeys : Migration
    {
        /// <summary>Adds the parking session foreign keys.</summary>
        /// <param name="migrationBuilder">The builder for migration operations.</param>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_CheckoutSyncTasks_ParkingSessions_SessionId",
                table: "CheckoutSyncTasks",
                column: "SessionId",
                principalTable: "ParkingSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LostTicketDocuments_ParkingSessions_SessionId",
                table: "LostTicketDocuments",
                column: "SessionId",
                principalTable: "ParkingSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <summary>Removes the parking session foreign keys.</summary>
        /// <param name="migrationBuilder">The builder for migration operations.</param>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CheckoutSyncTasks_ParkingSessions_SessionId",
                table: "CheckoutSyncTasks");

            migrationBuilder.DropForeignKey(
                name: "FK_LostTicketDocuments_ParkingSessions_SessionId",
                table: "LostTicketDocuments");
        }
    }
}
