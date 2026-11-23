using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictSlotTypesToStandardAndEv : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [ParkingSlots] SET [SlotType] = 0 WHERE [SlotType] NOT IN (0, 3);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
