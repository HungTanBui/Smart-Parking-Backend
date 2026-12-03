using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVneidLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VneidSubject",
                table: "Users",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VneidVerifiedAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_VneidSubject",
                table: "Users",
                column: "VneidSubject",
                unique: true,
                filter: "[VneidSubject] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_VneidSubject",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "VneidSubject",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "VneidVerifiedAt",
                table: "Users");
        }
    }
}
