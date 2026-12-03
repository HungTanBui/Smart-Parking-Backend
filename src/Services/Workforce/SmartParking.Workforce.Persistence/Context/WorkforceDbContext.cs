using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Context;

/// <summary>
/// Database of the Workforce service: shifts, duty positions, schedule, attendance, corrections, face enrollment and payroll.
/// Lots and staff live in other services and are referenced by id only (no foreign keys across databases).
/// </summary>
public class WorkforceDbContext : DbContext
{
    /// <summary>
    /// Creates the context.
    /// </summary>
    /// <param name="options">EF Core options.</param>
    public WorkforceDbContext(DbContextOptions<WorkforceDbContext> options) : base(options)
    {
    }

    /// <summary>Shift templates of each lot.</summary>
    public DbSet<Shift> Shifts => Set<Shift>();

    /// <summary>Who works which shift on which day.</summary>
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();

    /// <summary>Duty positions of each lot.</summary>
    public DbSet<LotPosition> LotPositions => Set<LotPosition>();

    /// <summary>Clock-in / clock-out records.</summary>
    public DbSet<Attendance> Attendances => Set<Attendance>();

    /// <summary>Staff requests to correct an attendance record.</summary>
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();

    /// <summary>Audit trail of attendance edits.</summary>
    public DbSet<AttendanceChangeLog> AttendanceChangeLogs => Set<AttendanceChangeLog>();

    /// <summary>Locked attendance periods.</summary>
    public DbSet<AttendancePeriodLock> AttendancePeriodLocks => Set<AttendancePeriodLock>();

    /// <summary>Face enrollments of staff.</summary>
    public DbSet<FaceEnrollment> FaceEnrollments => Set<FaceEnrollment>();

    /// <summary>Statutory payroll rules, one row per change of law.</summary>
    public DbSet<PayrollRuleSet> PayrollRuleSets => Set<PayrollRuleSet>();

    /// <summary>The company pay scale.</summary>
    public DbSet<PayGrade> PayGrades => Set<PayGrade>();

    /// <summary>How each person is paid.</summary>
    public DbSet<SalaryProfile> SalaryProfiles => Set<SalaryProfile>();

    /// <summary>Minimum-wage region and weekly rest day of each lot.</summary>
    public DbSet<LotPayrollSetting> LotPayrollSettings => Set<LotPayrollSetting>();

    /// <summary>Paid public holidays.</summary>
    public DbSet<PublicHoliday> PublicHolidays => Set<PublicHoliday>();

    /// <summary>Monthly payroll periods.</summary>
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();

    /// <summary>Payslips of the periods.</summary>
    public DbSet<Payslip> Payslips => Set<Payslip>();

    /// <summary>Overtime requests.</summary>
    public DbSet<OvertimeRequest> OvertimeRequests => Set<OvertimeRequest>();

    /// <summary>Leave requests.</summary>
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

    /// <summary>Shift swap requests.</summary>
    public DbSet<ShiftSwapRequest> ShiftSwapRequests => Set<ShiftSwapRequest>();

    /// <summary>Open, filled, and dismissed shift vacancies.</summary>
    public DbSet<ShiftVacancy> ShiftVacancies => Set<ShiftVacancy>();

    /// <summary>Audit trail of shift staff replacements.</summary>
    public DbSet<ShiftReplacementLog> ShiftReplacementLogs => Set<ShiftReplacementLog>();

    /// <summary>
    /// Stores every DateTime as UTC and marks values read back as UTC so the API always returns "...Z".
    /// </summary>
    /// <param name="configurationBuilder">The convention builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Applies the entity configurations of this assembly.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WorkforceDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new SmartParking.Shared.Infrastructure.Auditing.AuditLogConfiguration());
        base.OnModelCreating(modelBuilder);
    }
}
