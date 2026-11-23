using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Booking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConfirmedPaymentTransactionIdToReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ConfirmedPaymentTransactionId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ConfirmedPaymentTransactionId",
                table: "Reservations",
                column: "ConfirmedPaymentTransactionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reservations_ConfirmedPaymentTransactionId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ConfirmedPaymentTransactionId",
                table: "Reservations");
        }
    }
}
