using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueRefundReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_WalletTransactions_Refund_ReferenceId",
                table: "WalletTransactions",
                column: "ReferenceId",
                unique: true,
                filter: "[TransactionType] = N'Refund' AND [ReferenceId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_WalletTransactions_Refund_ReferenceId",
                table: "WalletTransactions");
        }
    }
}
