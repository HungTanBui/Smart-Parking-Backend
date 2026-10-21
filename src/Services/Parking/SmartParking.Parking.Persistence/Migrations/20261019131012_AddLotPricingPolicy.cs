using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLotPricingPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LotPricingPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    EffectiveFrom = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GraceMinutes = table.Column<int>(type: "int", nullable: false),
                    RoundingMinutes = table.Column<int>(type: "int", nullable: false),
                    FirstBlockMinutes = table.Column<int>(type: "int", nullable: false),
                    FirstBlockPrice = table.Column<long>(type: "bigint", nullable: false),
                    HourlyPrice = table.Column<long>(type: "bigint", nullable: false),
                    ExtendedBlockMinutes = table.Column<int>(type: "int", nullable: false),
                    ExtendedBlockPrice = table.Column<long>(type: "bigint", nullable: false),
                    OvernightFee = table.Column<long>(type: "bigint", nullable: false),
                    OvernightStart = table.Column<TimeOnly>(type: "time", nullable: false),
                    OvernightEnd = table.Column<TimeOnly>(type: "time", nullable: false),
                    MonthlyFee = table.Column<long>(type: "bigint", nullable: false),
                    MaxDynamicMultiplier = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotPricingPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LotPricingPolicies_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LotPricingPolicies_ParkingLotId_EffectiveFrom",
                table: "LotPricingPolicies",
                columns: new[] { "ParkingLotId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_LotPricingPolicies_ParkingLotId_Version",
                table: "LotPricingPolicies",
                columns: new[] { "ParkingLotId", "Version" },
                unique: true);

            // Every existing lot (the seeded 3D lot, lots created before this version) gets the default
            // tariff of SRS 3.5.1 as version 1, effective from the lot's creation
            migrationBuilder.Sql(@"
INSERT INTO [LotPricingPolicies] ([Id], [ParkingLotId], [Version], [EffectiveFrom], [CreatedAt], [CreatedBy],
    [GraceMinutes], [RoundingMinutes], [FirstBlockMinutes], [FirstBlockPrice], [HourlyPrice],
    [ExtendedBlockMinutes], [ExtendedBlockPrice], [OvernightFee], [OvernightStart], [OvernightEnd],
    [MonthlyFee], [MaxDynamicMultiplier])
SELECT NEWID(), l.[Id], 1, l.[CreatedAt], SYSUTCDATETIME(), NULL,
    15, 15, 90, 30000, 10000,
    720, 75000, 50000, '22:00', '06:00',
    1600000, 1.5
FROM [ParkingLots] AS l
WHERE NOT EXISTS (SELECT 1 FROM [LotPricingPolicies] AS p WHERE p.[ParkingLotId] = l.[Id]);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LotPricingPolicies");
        }
    }
}
