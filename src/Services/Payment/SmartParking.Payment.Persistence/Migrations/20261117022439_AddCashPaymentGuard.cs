using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Payment.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashPaymentGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_PaymentTransactions_Cash_Order_Type",
                table: "PaymentTransactions",
                columns: new[] { "OrderReferenceId", "PaymentType" },
                unique: true,
                filter: "[PaymentMethod] = 'Cash' AND [Status] IN ('Completed', 'Success') AND [OrderReferenceId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PaymentTransactions_Cash_Order_Type",
                table: "PaymentTransactions");
        }
    }
}
