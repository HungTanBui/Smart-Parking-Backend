﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <summary>
    /// Makes the weekly peak schedule the only peak source: tariff versions saved with only the legacy two-window
    /// columns get the equivalent schedule written into PeakWindowsJson, which then becomes NOT NULL.
    /// </summary>
    public partial class FillLegacyPeakWindows : Migration
    {
        /// <summary>
        /// Refuses to run when a legacy row would change price, fills the schedule of every legacy row exactly like
        /// PricingTerms.LegacyWindows(), then forbids NULL.
        /// </summary>
        /// <param name="migrationBuilder">Builder of the migration operations.</param>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A weekdays-only window running past midnight is priced on the entry day by the legacy rule but on the
            // start day by the schedule; converting it would change prices, so stop and let a person decide.
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1 FROM LotPricingPolicies
    WHERE PeakWindowsJson IS NULL
      AND PeakWeekdaysOnly = 1
      AND ((PeakStart > PeakEnd AND PeakEnd <> '00:00')
           OR (SecondPeakStart IS NOT NULL AND SecondPeakEnd IS NOT NULL
               AND SecondPeakStart > SecondPeakEnd AND SecondPeakEnd <> '00:00')))
    THROW 50001, 'FillLegacyPeakWindows: a weekdays-only legacy peak window runs past midnight; converting it would change prices. Nothing was changed.', 1;
");

            // Same windows, days and order as PricingTerms.LegacyWindows(), same JSON as PeakWindowsJsonConverter
            migrationBuilder.Sql(@"
UPDATE LotPricingPolicies
SET PeakWindowsJson =
    N'[{""start"":""' + CONVERT(varchar(5), PeakStart, 108) + N'"",""end"":""' + CONVERT(varchar(5), PeakEnd, 108) + N'"",""days"":'
    + CASE WHEN PeakWeekdaysOnly = 1 THEN N'[1,2,3,4,5]' ELSE N'[1,2,3,4,5,6,7]' END + N',""multiplier"":null}'
    + CASE WHEN SecondPeakStart IS NOT NULL AND SecondPeakEnd IS NOT NULL THEN
        N',{""start"":""' + CONVERT(varchar(5), SecondPeakStart, 108) + N'"",""end"":""' + CONVERT(varchar(5), SecondPeakEnd, 108) + N'"",""days"":'
        + CASE WHEN PeakWeekdaysOnly = 1 THEN N'[1,2,3,4,5]' ELSE N'[1,2,3,4,5,6,7]' END + N',""multiplier"":null}'
      ELSE N'' END
    + N']'
WHERE PeakWindowsJson IS NULL;
");

            // No default value: an empty schedule would silently drop every peak price
            migrationBuilder.AlterColumn<string>(
                name: "PeakWindowsJson",
                table: "LotPricingPolicies",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);
        }

        /// <summary>
        /// Allows NULL again. The filled-in schedules stay: they price exactly like the legacy columns next to them.
        /// </summary>
        /// <param name="migrationBuilder">Builder of the migration operations.</param>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "PeakWindowsJson",
                table: "LotPricingPolicies",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");
        }
    }
}
