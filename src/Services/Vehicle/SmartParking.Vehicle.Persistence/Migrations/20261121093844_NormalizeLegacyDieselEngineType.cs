using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Vehicle.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeLegacyDieselEngineType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [Vehicles] SET [EngineType] = N'gas/oil' WHERE LOWER(LTRIM(RTRIM([EngineType]))) = N'diesel';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
