using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIndexesAndDeleteRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionOrders_MonthlySubscriptions_MonthlySubscriptionId",
                table: "SubscriptionOrders");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_Status_StartTime_Id",
                table: "Reservations",
                columns: new[] { "Status", "StartTime", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySubscriptions_Status_EndDate_Id",
                table: "MonthlySubscriptions",
                columns: new[] { "Status", "EndDate", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionOrders_MonthlySubscriptions_MonthlySubscriptionId",
                table: "SubscriptionOrders",
                column: "MonthlySubscriptionId",
                principalTable: "MonthlySubscriptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionOrders_MonthlySubscriptions_MonthlySubscriptionId",
                table: "SubscriptionOrders");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_Status_StartTime_Id",
                table: "Reservations");

            migrationBuilder.DropIndex(
                name: "IX_MonthlySubscriptions_Status_EndDate_Id",
                table: "MonthlySubscriptions");

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionOrders_MonthlySubscriptions_MonthlySubscriptionId",
                table: "SubscriptionOrders",
                column: "MonthlySubscriptionId",
                principalTable: "MonthlySubscriptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
