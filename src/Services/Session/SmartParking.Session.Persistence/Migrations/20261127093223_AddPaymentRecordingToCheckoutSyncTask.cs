using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentRecordingToCheckoutSyncTask : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsPaymentRecording",
                table: "CheckoutSyncTasks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PaymentRecorded",
                table: "CheckoutSyncTasks",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NeedsPaymentRecording",
                table: "CheckoutSyncTasks");

            migrationBuilder.DropColumn(
                name: "PaymentRecorded",
                table: "CheckoutSyncTasks");
        }
    }
}
