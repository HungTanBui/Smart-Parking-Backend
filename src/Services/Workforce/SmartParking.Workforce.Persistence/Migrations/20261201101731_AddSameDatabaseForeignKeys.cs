using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSameDatabaseForeignKeys : Migration
    {
        /// <summary>Adds the vacancy and payroll foreign keys and their indexes.</summary>
        /// <param name="migrationBuilder">The builder for migration operations.</param>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ShiftVacancies_LeaveRequestId",
                table: "ShiftVacancies",
                column: "LeaveRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftVacancies_PositionId",
                table: "ShiftVacancies",
                column: "PositionId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftVacancies_ShiftId",
                table: "ShiftVacancies",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPeriods_RuleSetId",
                table: "PayrollPeriods",
                column: "RuleSetId");

            migrationBuilder.AddForeignKey(
                name: "FK_PayrollPeriods_PayrollRuleSets_RuleSetId",
                table: "PayrollPeriods",
                column: "RuleSetId",
                principalTable: "PayrollRuleSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftVacancies_LeaveRequests_LeaveRequestId",
                table: "ShiftVacancies",
                column: "LeaveRequestId",
                principalTable: "LeaveRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftVacancies_LotPositions_PositionId",
                table: "ShiftVacancies",
                column: "PositionId",
                principalTable: "LotPositions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftVacancies_Shifts_ShiftId",
                table: "ShiftVacancies",
                column: "ShiftId",
                principalTable: "Shifts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <summary>Removes the vacancy and payroll foreign keys and their indexes.</summary>
        /// <param name="migrationBuilder">The builder for migration operations.</param>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PayrollPeriods_PayrollRuleSets_RuleSetId",
                table: "PayrollPeriods");

            migrationBuilder.DropForeignKey(
                name: "FK_ShiftVacancies_LeaveRequests_LeaveRequestId",
                table: "ShiftVacancies");

            migrationBuilder.DropForeignKey(
                name: "FK_ShiftVacancies_LotPositions_PositionId",
                table: "ShiftVacancies");

            migrationBuilder.DropForeignKey(
                name: "FK_ShiftVacancies_Shifts_ShiftId",
                table: "ShiftVacancies");

            migrationBuilder.DropIndex(
                name: "IX_ShiftVacancies_LeaveRequestId",
                table: "ShiftVacancies");

            migrationBuilder.DropIndex(
                name: "IX_ShiftVacancies_PositionId",
                table: "ShiftVacancies");

            migrationBuilder.DropIndex(
                name: "IX_ShiftVacancies_ShiftId",
                table: "ShiftVacancies");

            migrationBuilder.DropIndex(
                name: "IX_PayrollPeriods_RuleSetId",
                table: "PayrollPeriods");
        }
    }
}
