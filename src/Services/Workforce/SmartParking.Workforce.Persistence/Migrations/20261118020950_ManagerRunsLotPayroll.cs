using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <summary>
    /// Each lot's manager now runs the lot's payroll and the admin no longer pays the managers: the managers' periods
    /// (no lot, with their payslips and lines by cascade), the managers' salary profiles and the manager pay grades
    /// (category 2) are removed, then every period must have a lot. Down restores the schema, not that data.
    /// </summary>
    public partial class ManagerRunsLotPayroll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [PayrollPeriods] WHERE [ParkingLotId] IS NULL;");
            migrationBuilder.Sql("DELETE p FROM [SalaryProfiles] p INNER JOIN [PayGrades] g ON g.[Id] = p.[PayGradeId] WHERE g.[Category] = 2;");
            migrationBuilder.Sql("DELETE FROM [PayGrades] WHERE [Category] = 2;");

            migrationBuilder.DropIndex(
                name: "IX_PayrollPeriods_ParkingLotId_Year_Month",
                table: "PayrollPeriods");

            migrationBuilder.DropIndex(
                name: "UX_PayrollPeriods_Managers_Month",
                table: "PayrollPeriods");

            migrationBuilder.AlterColumn<Guid>(
                name: "ParkingLotId",
                table: "PayrollPeriods",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPeriods_ParkingLotId_Year_Month",
                table: "PayrollPeriods",
                columns: new[] { "ParkingLotId", "Year", "Month" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PayrollPeriods_ParkingLotId_Year_Month",
                table: "PayrollPeriods");

            migrationBuilder.AlterColumn<Guid>(
                name: "ParkingLotId",
                table: "PayrollPeriods",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPeriods_ParkingLotId_Year_Month",
                table: "PayrollPeriods",
                columns: new[] { "ParkingLotId", "Year", "Month" },
                unique: true,
                filter: "[ParkingLotId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PayrollPeriods_Managers_Month",
                table: "PayrollPeriods",
                columns: new[] { "Year", "Month" },
                unique: true,
                filter: "[ParkingLotId] IS NULL");
        }
    }
}
