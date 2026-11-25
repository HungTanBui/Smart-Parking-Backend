using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartParking.Workforce.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPayrollAndStaffRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LeaveRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Days = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LotPayrollSettings",
                columns: table => new
                {
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Region = table.Column<int>(type: "int", nullable: false),
                    WeeklyRestDay = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotPayrollSettings", x => x.ParkingLotId);
                });

            migrationBuilder.CreateTable(
                name: "OvertimeRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Minutes = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OvertimeRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayGrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    MonthlySalary = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PositionAllowance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayGrades", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayrollPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RuleSetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StandardDays = table.Column<int>(type: "int", nullable: false),
                    MissingProfiles = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CalculatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FinalizedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FinalizedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollPeriods", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PayrollRuleSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    MinimumWageRegion1 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumWageRegion2 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumWageRegion3 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumWageRegion4 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumHourlyRegion1 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumHourlyRegion2 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumHourlyRegion3 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MinimumHourlyRegion4 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ReferenceWage = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    InsuranceCapMultiplier = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    UnemploymentCapMultiplier = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployeeSocialRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployeeHealthRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployeeUnemploymentRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployerSocialRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployerHealthRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    EmployerUnemploymentRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    UnionFeeRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    PersonalDeduction = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DependentDeduction = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxBracketLimit1 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxBracketLimit2 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxBracketLimit3 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxBracketLimit4 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxRate1 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxRate2 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxRate3 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxRate4 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxRate5 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    FlatTaxRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    FlatTaxThreshold = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OvertimeNormalRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    OvertimeRestDayRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    OvertimeHolidayRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    NightPremiumRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    NightOvertimeExtraRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    ProbationRate = table.Column<decimal>(type: "decimal(9,6)", nullable: false),
                    MealTaxExemptCap = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollRuleSets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PublicHolidays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicHolidays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShiftSwapRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequesterAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ColleagueId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ColleagueAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftSwapRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SalaryProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractType = table.Column<int>(type: "int", nullable: false),
                    PayGradeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HourlyRate = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ResponsibilityAllowance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MealAllowance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Dependents = table.Column<int>(type: "int", nullable: false),
                    LongTermContract = table.Column<bool>(type: "bit", nullable: false),
                    EmploymentStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalaryProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalaryProfiles_PayGrades_PayGradeId",
                        column: x => x.PayGradeId,
                        principalTable: "PayGrades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Payslips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayrollPeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StaffName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    GradeTitle = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContractType = table.Column<int>(type: "int", nullable: false),
                    PaidDays = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    PremiumMinutes = table.Column<int>(type: "int", nullable: false),
                    Gross = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    EmployeeInsurance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TaxableIncome = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    AssessableIncome = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Tax = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Bonus = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Advance = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Deduction = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    AdjustmentNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Net = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    EmployerCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payslips", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Payslips_PayrollPeriods_PayrollPeriodId",
                        column: x => x.PayrollPeriodId,
                        principalTable: "PayrollPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PayslipLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayslipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Group = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    Rate = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayslipLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayslipLines_Payslips_PayslipId",
                        column: x => x.PayslipId,
                        principalTable: "Payslips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_ParkingLotId_Status",
                table: "LeaveRequests",
                columns: new[] { "ParkingLotId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_StaffUserId_FromDate",
                table: "LeaveRequests",
                columns: new[] { "StaffUserId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_ParkingLotId_Status",
                table: "OvertimeRequests",
                columns: new[] { "ParkingLotId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_ShiftAssignmentId",
                table: "OvertimeRequests",
                column: "ShiftAssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequests_StaffUserId_WorkDate",
                table: "OvertimeRequests",
                columns: new[] { "StaffUserId", "WorkDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PayGrades_Code",
                table: "PayGrades",
                column: "Code",
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRuleSets_EffectiveFrom",
                table: "PayrollRuleSets",
                column: "EffectiveFrom",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayslipLines_PayslipId",
                table: "PayslipLines",
                column: "PayslipId");

            migrationBuilder.CreateIndex(
                name: "IX_Payslips_PayrollPeriodId_StaffUserId",
                table: "Payslips",
                columns: new[] { "PayrollPeriodId", "StaffUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payslips_StaffUserId",
                table: "Payslips",
                column: "StaffUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PublicHolidays_Date",
                table: "PublicHolidays",
                column: "Date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalaryProfiles_PayGradeId",
                table: "SalaryProfiles",
                column: "PayGradeId");

            migrationBuilder.CreateIndex(
                name: "IX_SalaryProfiles_StaffUserId",
                table: "SalaryProfiles",
                column: "StaffUserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ColleagueId",
                table: "ShiftSwapRequests",
                column: "ColleagueId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ParkingLotId_Status",
                table: "ShiftSwapRequests",
                columns: new[] { "ParkingLotId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_RequesterId",
                table: "ShiftSwapRequests",
                column: "RequesterId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeaveRequests");

            migrationBuilder.DropTable(
                name: "LotPayrollSettings");

            migrationBuilder.DropTable(
                name: "OvertimeRequests");

            migrationBuilder.DropTable(
                name: "PayrollRuleSets");

            migrationBuilder.DropTable(
                name: "PayslipLines");

            migrationBuilder.DropTable(
                name: "PublicHolidays");

            migrationBuilder.DropTable(
                name: "SalaryProfiles");

            migrationBuilder.DropTable(
                name: "ShiftSwapRequests");

            migrationBuilder.DropTable(
                name: "Payslips");

            migrationBuilder.DropTable(
                name: "PayGrades");

            migrationBuilder.DropTable(
                name: "PayrollPeriods");
        }
    }
}
