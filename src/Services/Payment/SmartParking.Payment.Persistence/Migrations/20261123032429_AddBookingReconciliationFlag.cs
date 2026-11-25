using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingReconciliationFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsBookingReconciliation",
                table: "PaymentTransactions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_NeedsBookingReconciliation",
                table: "PaymentTransactions",
                column: "NeedsBookingReconciliation",
                filter: "[NeedsBookingReconciliation] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_NeedsBookingReconciliation",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "NeedsBookingReconciliation",
                table: "PaymentTransactions");
        }
    }
}
