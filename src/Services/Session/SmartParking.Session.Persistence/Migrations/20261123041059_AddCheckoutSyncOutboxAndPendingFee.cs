using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckoutSyncOutboxAndPendingFee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BookingCompleted",
                table: "ParkingSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FeePendingReconciliation",
                table: "ParkingSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FeeReconciledAtUtc",
                table: "ParkingSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SlotReleased",
                table: "ParkingSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CheckoutSyncTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SlotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SlotCode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    EntryLicensePlate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NeedsFeeReconciliation = table.Column<bool>(type: "bit", nullable: false),
                    FeeReconciled = table.Column<bool>(type: "bit", nullable: false),
                    NeedsSlotRelease = table.Column<bool>(type: "bit", nullable: false),
                    SlotReleased = table.Column<bool>(type: "bit", nullable: false),
                    NeedsBookingCompletion = table.Column<bool>(type: "bit", nullable: false),
                    BookingCompleted = table.Column<bool>(type: "bit", nullable: false),
                    RetryCount = table.Column<int>(type: "int", nullable: false),
                    NextRetryAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutSyncTasks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutSyncTasks_Pending_NextRetryAtUtc",
                table: "CheckoutSyncTasks",
                column: "NextRetryAtUtc",
                filter: "[CompletedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutSyncTasks_SessionId",
                table: "CheckoutSyncTasks",
                column: "SessionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckoutSyncTasks");

            migrationBuilder.DropColumn(
                name: "BookingCompleted",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "FeePendingReconciliation",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "FeeReconciledAtUtc",
                table: "ParkingSessions");

            migrationBuilder.DropColumn(
                name: "SlotReleased",
                table: "ParkingSessions");
        }
    }
}
