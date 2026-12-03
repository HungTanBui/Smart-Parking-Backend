using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Vehicle.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequireVehicleAutoPaymentConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing flags may have been set by the old form default without wallet consent.
            migrationBuilder.Sql("UPDATE [Vehicles] SET [AutoPayment] = 0 WHERE [AutoPayment] = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Previous flags cannot establish consent and are intentionally left disabled.
        }
    }
}
