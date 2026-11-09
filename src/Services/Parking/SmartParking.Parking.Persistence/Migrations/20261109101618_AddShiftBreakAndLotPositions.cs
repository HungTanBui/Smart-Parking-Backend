using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Parking.Persistence.Migrations
{
    /// <summary>
    /// Fixed break window per shift + duty positions per parking lot.
    /// Existing data is carried over: shifts with a break get it in the middle of the shift (rounded to 15 minutes),
    /// every lot gets its starting positions, and assignments move from the old 4-value enum to those rows.
    /// </summary>
    public partial class AddShiftBreakAndLotPositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Break start of each shift, then of each assignment snapshot (middle of the shift, rounded to 15 min).
            migrationBuilder.AddColumn<TimeOnly>(
                name: "BreakStartTime",
                table: "Shifts",
                type: "time",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE s
                SET BreakStartTime = DATEADD(MINUTE,
                    ((CASE WHEN d.Duration = 0 THEN 1440 ELSE d.Duration END - s.BreakMinutes) / 2) / 15 * 15,
                    s.StartTime)
                FROM Shifts s
                CROSS APPLY (SELECT (DATEDIFF(MINUTE, s.StartTime, s.EndTime) + 1440) % 1440 AS Duration) d
                WHERE s.BreakMinutes > 0;
                """);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BreakStartsAt",
                table: "ShiftAssignments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE ShiftAssignments
                SET BreakStartsAt = DATEADD(MINUTE,
                    ((DATEDIFF(MINUTE, StartsAt, EndsAt) - BreakMinutes) / 2) / 15 * 15,
                    StartsAt)
                WHERE BreakMinutes > 0;
                """);

            // 2. Duty positions of each lot.
            migrationBuilder.CreateTable(
                name: "LotPositions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotPositions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LotPositions_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LotPositions_ParkingLotId_Name",
                table: "LotPositions",
                columns: new[] { "ParkingLotId", "Name" },
                unique: true);

            // Same starting lists as LotPositionSeeder (which covers lots created after this migration).
            migrationBuilder.Sql("""
                DECLARE @Lists TABLE (Code nvarchar(100) NULL, Name nvarchar(50) NOT NULL, SortOrder int NOT NULL);
                INSERT INTO @Lists (Code, Name, SortOrder) VALUES
                    (N'bai-xe-nguyen-hue', N'Cổng vào', 10), (N'bai-xe-nguyen-hue', N'Cổng ra', 20),
                    (N'bai-xe-nguyen-hue', N'Trực quầy', 30), (N'bai-xe-nguyen-hue', N'Tuần tra các tầng', 40),
                    (N'lot-outdoor', N'Cổng vào', 10), (N'lot-outdoor', N'Cổng ra', 20),
                    (N'lot-outdoor', N'Trực quầy', 30), (N'lot-outdoor', N'Tuần tra bãi', 40),
                    (N'lot-underground', N'Cổng vào', 10), (N'lot-underground', N'Cổng ra', 20),
                    (N'lot-underground', N'Trực quầy', 30), (N'lot-underground', N'Tuần tra tầng B1', 40),
                    (N'lot-underground', N'Tuần tra tầng B2', 50), (N'lot-underground', N'Khu sạc EV', 60),
                    (NULL, N'Cổng vào', 10), (NULL, N'Cổng ra', 20), (NULL, N'Trực quầy', 30), (NULL, N'Tuần tra bãi', 40);

                INSERT INTO LotPositions (Id, ParkingLotId, Name, SortOrder, IsActive, CreatedAt)
                SELECT NEWID(), l.Id, x.Name, x.SortOrder, 1, SYSDATETIMEOFFSET()
                FROM ParkingLots l
                JOIN @Lists x ON x.Code = l.Code
                    OR (x.Code IS NULL AND NOT EXISTS (SELECT 1 FROM @Lists k WHERE k.Code = l.Code));
                """);

            // 3. Assignments: old enum value -> the lot's matching position (patrol -> the first "Tuần tra…").
            migrationBuilder.AddColumn<Guid>(
                name: "PositionId",
                table: "ShiftAssignments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PositionName",
                table: "ShiftAssignments",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE a
                SET PositionId = p.Id, PositionName = p.Name
                FROM ShiftAssignments a
                CROSS APPLY (
                    SELECT TOP 1 lp.Id, lp.Name
                    FROM LotPositions lp
                    WHERE lp.ParkingLotId = a.ParkingLotId
                      AND (  (a.Position = N'EntryLane' AND lp.Name = N'Cổng vào')
                          OR (a.Position = N'ExitLane' AND lp.Name = N'Cổng ra')
                          OR (a.Position = N'Counter' AND lp.Name = N'Trực quầy')
                          OR (a.Position = N'Patrol' AND lp.Name LIKE N'Tuần tra%'))
                    ORDER BY lp.SortOrder
                ) p;

                -- Anything left (unknown value) falls back to the lot's first position.
                UPDATE a
                SET PositionId = p.Id, PositionName = p.Name
                FROM ShiftAssignments a
                CROSS APPLY (
                    SELECT TOP 1 lp.Id, lp.Name FROM LotPositions lp
                    WHERE lp.ParkingLotId = a.ParkingLotId ORDER BY lp.SortOrder
                ) p
                WHERE a.PositionId IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "PositionId",
                table: "ShiftAssignments",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PositionName",
                table: "ShiftAssignments",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "Position",
                table: "ShiftAssignments");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_PositionId",
                table: "ShiftAssignments",
                column: "PositionId");

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftAssignments_LotPositions_PositionId",
                table: "ShiftAssignments",
                column: "PositionId",
                principalTable: "LotPositions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Position",
                table: "ShiftAssignments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Counter");

            migrationBuilder.Sql("""
                UPDATE ShiftAssignments SET Position = CASE
                    WHEN PositionName = N'Cổng vào' THEN N'EntryLane'
                    WHEN PositionName = N'Cổng ra' THEN N'ExitLane'
                    WHEN PositionName LIKE N'Tuần tra%' THEN N'Patrol'
                    ELSE N'Counter' END;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_ShiftAssignments_LotPositions_PositionId",
                table: "ShiftAssignments");

            migrationBuilder.DropIndex(
                name: "IX_ShiftAssignments_PositionId",
                table: "ShiftAssignments");

            migrationBuilder.DropTable(
                name: "LotPositions");

            migrationBuilder.DropColumn(
                name: "BreakStartTime",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "BreakStartsAt",
                table: "ShiftAssignments");

            migrationBuilder.DropColumn(
                name: "PositionId",
                table: "ShiftAssignments");

            migrationBuilder.DropColumn(
                name: "PositionName",
                table: "ShiftAssignments");
        }
    }
}
