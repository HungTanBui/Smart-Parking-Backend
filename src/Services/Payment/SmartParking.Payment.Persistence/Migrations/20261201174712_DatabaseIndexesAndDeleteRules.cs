using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DatabaseIndexesAndDeleteRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WalletTransactions_Wallets_WalletId",
                table: "WalletTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_WalletTransactions_WalletId_CreatedAt_Id",
                table: "WalletTransactions",
                columns: new[] { "WalletId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_CreatedAt_Id",
                table: "PaymentTransactions",
                columns: new[] { "CreatedAt", "Id" },
                filter: "[Status] = 'Pending'");

            migrationBuilder.AddForeignKey(
                name: "FK_WalletTransactions_Wallets_WalletId",
                table: "WalletTransactions",
                column: "WalletId",
                principalTable: "Wallets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WalletTransactions_Wallets_WalletId",
                table: "WalletTransactions");

            migrationBuilder.DropIndex(
                name: "IX_WalletTransactions_WalletId_CreatedAt_Id",
                table: "WalletTransactions");

            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_CreatedAt_Id",
                table: "PaymentTransactions");

            migrationBuilder.AddForeignKey(
                name: "FK_WalletTransactions_Wallets_WalletId",
                table: "WalletTransactions",
                column: "WalletId",
                principalTable: "Wallets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
