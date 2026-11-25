using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OnePendingPerUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_Reservations_User_Pending",
                table: "Reservations",
                column: "UserId",
                unique: true,
                filter: "[Status] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Reservations_User_Pending",
                table: "Reservations");
        }
    }
}
