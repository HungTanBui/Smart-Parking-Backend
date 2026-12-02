using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Configurations;

/// <summary>Column types shared by the payroll tables.</summary>
internal static class PayrollColumns
{
    /// <summary>Money in đồng with room for unrounded unit rates.</summary>
    public const string Money = "decimal(18,2)";

    /// <summary>Rates and multipliers.</summary>
    public const string Rate = "decimal(9,6)";

    /// <summary>Days and hours.</summary>
    public const string Quantity = "decimal(18,4)";
}

/// <summary>Maps <see cref="PayrollRuleSet"/>.</summary>
public class PayrollRuleSetConfiguration : IEntityTypeConfiguration<PayrollRuleSet>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<PayrollRuleSet> builder)
    {
        builder.ToTable("PayrollRuleSets");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.EffectiveFrom).IsUnique();
        builder.Property(x => x.Note).HasMaxLength(500);
        foreach (var p in builder.Metadata.GetProperties().Where(p => p.ClrType == typeof(decimal)))
        {
            p.SetColumnType(p.Name.EndsWith("Rate", StringComparison.Ordinal) || p.Name.EndsWith("Multiplier", StringComparison.Ordinal)
                ? PayrollColumns.Rate
                : PayrollColumns.Money);
        }
    }
}

/// <summary>Maps <see cref="PayGrade"/>.</summary>
public class PayGradeConfiguration : IEntityTypeConfiguration<PayGrade>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<PayGrade> builder)
    {
        builder.ToTable("PayGrades");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(PayGrade.CodeMaxLength).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(PayGrade.TitleMaxLength).IsRequired();
        builder.Property(x => x.MonthlySalary).HasColumnType(PayrollColumns.Money);
        builder.Property(x => x.PositionAllowance).HasColumnType(PayrollColumns.Money);
        // Codes are unique inside a lot's scale (and inside the starting scale, where the lot is null)
        builder.HasIndex(x => new { x.ParkingLotId, x.Code }).IsUnique();
    }
}

/// <summary>Maps <see cref="SalaryProfile"/>.</summary>
public class SalaryProfileConfiguration : IEntityTypeConfiguration<SalaryProfile>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<SalaryProfile> builder)
    {
        builder.ToTable("SalaryProfiles");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.StaffUserId).IsUnique();
        builder.Property(x => x.HourlyRate).HasColumnType(PayrollColumns.Money);
        builder.Property(x => x.ResponsibilityAllowance).HasColumnType(PayrollColumns.Money);
        builder.Property(x => x.MealAllowance).HasColumnType(PayrollColumns.Money);
        builder.HasOne(x => x.PayGrade).WithMany().HasForeignKey(x => x.PayGradeId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Maps <see cref="LotPayrollSetting"/>.</summary>
public class LotPayrollSettingConfiguration : IEntityTypeConfiguration<LotPayrollSetting>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<LotPayrollSetting> builder)
    {
        builder.ToTable("LotPayrollSettings");
        builder.HasKey(x => x.ParkingLotId);
        builder.Property(x => x.ParkingLotId).ValueGeneratedNever();
    }
}

/// <summary>Maps <see cref="PublicHoliday"/>.</summary>
public class PublicHolidayConfiguration : IEntityTypeConfiguration<PublicHoliday>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<PublicHoliday> builder)
    {
        builder.ToTable("PublicHolidays");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(PublicHoliday.NameMaxLength).IsRequired();
        // One public holiday per date, and one own day off per date for each lot (a yearly day is stored on its first date)
        builder.HasIndex(x => new { x.ParkingLotId, x.Date }).IsUnique();
    }
}

/// <summary>Maps <see cref="PayrollPeriod"/>.</summary>
public class PayrollPeriodConfiguration : IEntityTypeConfiguration<PayrollPeriod>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<PayrollPeriod> builder)
    {
        builder.ToTable("PayrollPeriods");
        builder.HasKey(x => x.Id);
        builder.Ignore(x => x.FirstDay);
        builder.Ignore(x => x.LastDay);
        builder.Property(x => x.MissingProfiles).HasMaxLength(4000);
        // One period per lot and month
        builder.HasIndex(x => new { x.ParkingLotId, x.Year, x.Month }).IsUnique();
        builder.HasOne<PayrollRuleSet>().WithMany().HasForeignKey(x => x.RuleSetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Payslips).WithOne().HasForeignKey(x => x.PayrollPeriodId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Payslips).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Maps <see cref="Payslip"/>.</summary>
public class PayslipConfiguration : IEntityTypeConfiguration<Payslip>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<Payslip> builder)
    {
        builder.ToTable("Payslips");
        builder.HasKey(x => x.Id);
        // Ids are set by the domain; a recalculation adds new payslips to a tracked period, which EF Core must insert
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Ignore(x => x.Adjustments);
        builder.Property(x => x.StaffName).HasMaxLength(200);
        builder.Property(x => x.GradeTitle).HasMaxLength(PayGrade.TitleMaxLength);
        builder.Property(x => x.AdjustmentNote).HasMaxLength(500);
        builder.Property(x => x.PaidDays).HasColumnType(PayrollColumns.Quantity);
        foreach (var name in new[]
                 {
                     nameof(Payslip.Gross), nameof(Payslip.EmployeeInsurance), nameof(Payslip.TaxableIncome),
                     nameof(Payslip.AssessableIncome), nameof(Payslip.Tax), nameof(Payslip.Bonus), nameof(Payslip.Advance),
                     nameof(Payslip.Deduction), nameof(Payslip.Net), nameof(Payslip.EmployerCost)
                 })
        {
            builder.Property(name).HasColumnType(PayrollColumns.Money);
        }

        builder.HasIndex(x => new { x.PayrollPeriodId, x.StaffUserId }).IsUnique();
        builder.HasIndex(x => x.StaffUserId);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PayslipId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Maps <see cref="PayslipLine"/>.</summary>
public class PayslipLineConfiguration : IEntityTypeConfiguration<PayslipLine>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<PayslipLine> builder)
    {
        builder.ToTable("PayslipLines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Label).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Quantity).HasColumnType(PayrollColumns.Quantity);
        builder.Property(x => x.Rate).HasColumnType(PayrollColumns.Quantity);
        builder.Property(x => x.Amount).HasColumnType(PayrollColumns.Money);
    }
}

/// <summary>Maps <see cref="OvertimeRequest"/>.</summary>
public class OvertimeRequestConfiguration : IEntityTypeConfiguration<OvertimeRequest>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<OvertimeRequest> builder)
    {
        builder.ToTable("OvertimeRequests");
        builder.HasIndex(x => new { x.StaffUserId, x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.ParkingLotId, x.CreatedAt, x.Id });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).HasMaxLength(OvertimeRequest.TextMaxLength).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(OvertimeRequest.TextMaxLength);
        builder.HasIndex(x => new { x.ParkingLotId, x.Status });
        builder.HasIndex(x => new { x.StaffUserId, x.WorkDate });
        builder.HasIndex(x => x.ShiftAssignmentId);
    }
}

/// <summary>Maps <see cref="LeaveRequest"/>.</summary>
public class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<LeaveRequest> builder)
    {
        builder.ToTable("LeaveRequests");
        builder.HasIndex(x => new { x.StaffUserId, x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.ParkingLotId, x.CreatedAt, x.Id });
        builder.HasKey(x => x.Id);
        builder.Ignore(x => x.IsPaid);
        builder.Property(x => x.Days).HasColumnType(PayrollColumns.Quantity);
        builder.Property(x => x.Reason).HasMaxLength(LeaveRequest.TextMaxLength).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(LeaveRequest.TextMaxLength);
        builder.HasIndex(x => new { x.ParkingLotId, x.Status });
        builder.HasIndex(x => new { x.StaffUserId, x.FromDate });
    }
}

/// <summary>Maps <see cref="ShiftSwapRequest"/>.</summary>
public class ShiftSwapRequestConfiguration : IEntityTypeConfiguration<ShiftSwapRequest>
{
    /// <summary>Configures the table.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<ShiftSwapRequest> builder)
    {
        builder.ToTable("ShiftSwapRequests");
        builder.HasIndex(x => new { x.RequesterId, x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.ColleagueId, x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.ParkingLotId, x.CreatedAt, x.Id });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Message).HasMaxLength(ShiftSwapRequest.TextMaxLength).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(ShiftSwapRequest.TextMaxLength);
        builder.HasIndex(x => new { x.ParkingLotId, x.Status });
        builder.HasIndex(x => x.RequesterId);
        builder.HasIndex(x => x.ColleagueId);
    }
}
