using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <summary>
    /// Data only: the four public holidays on a fixed solar date (1/1, 30/4, 1/5, 2/9) now repeat every year from their
    /// first seeded year, and their later one-time copies (the 2027 rows of the starting data) are removed. The holidays
    /// that move each year (Tết, Giỗ Tổ, make-up days, the extra National Day) stay one-time rows.
    /// </summary>
    public partial class NationalFixedHolidaysYearly : Migration
    {
        /// <summary>
        /// Marks the earliest national row of each fixed date as yearly and drops the later national copies.
        /// </summary>
        /// <param name="migrationBuilder">The migration builder.</param>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE h SET RepeatsYearly = 1
                FROM PublicHolidays h
                WHERE h.ParkingLotId IS NULL
                  AND ((MONTH(h.Date) = 1 AND DAY(h.Date) = 1) OR (MONTH(h.Date) = 4 AND DAY(h.Date) = 30)
                    OR (MONTH(h.Date) = 5 AND DAY(h.Date) = 1) OR (MONTH(h.Date) = 9 AND DAY(h.Date) = 2))
                  AND NOT EXISTS (SELECT 1 FROM PublicHolidays e
                                  WHERE e.ParkingLotId IS NULL AND MONTH(e.Date) = MONTH(h.Date) AND DAY(e.Date) = DAY(h.Date)
                                    AND e.Date < h.Date);

                DELETE h FROM PublicHolidays h
                WHERE h.ParkingLotId IS NULL AND h.RepeatsYearly = 0
                  AND EXISTS (SELECT 1 FROM PublicHolidays y
                              WHERE y.ParkingLotId IS NULL AND y.RepeatsYearly = 1
                                AND MONTH(y.Date) = MONTH(h.Date) AND DAY(y.Date) = DAY(h.Date) AND y.Date < h.Date);
                """);
        }

        /// <summary>
        /// Turns the four fixed dates back into one-time rows and restores their 2027 copies.
        /// </summary>
        /// <param name="migrationBuilder">The migration builder.</param>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE PublicHolidays SET RepeatsYearly = 0
                WHERE ParkingLotId IS NULL AND Date IN ('2026-01-01', '2026-04-30', '2026-05-01', '2026-09-02');

                INSERT INTO PublicHolidays (Id, ParkingLotId, Date, Name, RepeatsYearly)
                SELECT NEWID(), NULL, v.Date, v.Name, 0
                FROM (VALUES ('2027-01-01', N'Tết Dương lịch'), ('2027-04-30', N'Ngày Chiến thắng'),
                             ('2027-05-01', N'Quốc tế Lao động'), ('2027-09-02', N'Quốc khánh')) v(Date, Name)
                WHERE NOT EXISTS (SELECT 1 FROM PublicHolidays h WHERE h.ParkingLotId IS NULL AND h.Date = v.Date);
                """);
        }
    }
}
