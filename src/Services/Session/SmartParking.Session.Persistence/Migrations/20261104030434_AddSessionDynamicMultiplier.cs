using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Session.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionDynamicMultiplier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DynamicMultiplier",
                table: "ParkingSessions",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 1.0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DynamicMultiplier",
                table: "ParkingSessions");
        }
    }
}
