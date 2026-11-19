using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LotDayOffRepeatsYearly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RepeatsYearly",
                table: "PublicHolidays",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RepeatsYearly",
                table: "PublicHolidays");
        }
    }
}
