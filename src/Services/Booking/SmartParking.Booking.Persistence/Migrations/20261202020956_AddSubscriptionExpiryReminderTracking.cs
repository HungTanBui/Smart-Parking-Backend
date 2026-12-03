using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionExpiryReminderTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LastExpiryReminderDays",
                table: "MonthlySubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastExpiryReminderPeriodEndUtc",
                table: "MonthlySubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastExpiryReminderSentAtUtc",
                table: "MonthlySubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlySubscriptions_Status_EndDate",
                table: "MonthlySubscriptions",
                columns: new[] { "Status", "EndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MonthlySubscriptions_Status_EndDate",
                table: "MonthlySubscriptions");

            migrationBuilder.DropColumn(
                name: "LastExpiryReminderDays",
                table: "MonthlySubscriptions");

            migrationBuilder.DropColumn(
                name: "LastExpiryReminderPeriodEndUtc",
                table: "MonthlySubscriptions");

            migrationBuilder.DropColumn(
                name: "LastExpiryReminderSentAtUtc",
                table: "MonthlySubscriptions");
        }
    }
}
