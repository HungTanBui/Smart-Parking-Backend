using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletSettingsAndLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DailySpendingLimit",
                table: "Wallets",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 5000000m);

            migrationBuilder.AddColumn<decimal>(
                name: "LowBalanceAlertThreshold",
                table: "Wallets",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 50000m);

            migrationBuilder.AddColumn<decimal>(
                name: "PinFreePaymentLimit",
                table: "Wallets",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 1000000m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DailySpendingLimit",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "LowBalanceAlertThreshold",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "PinFreePaymentLimit",
                table: "Wallets");
        }
    }
}
