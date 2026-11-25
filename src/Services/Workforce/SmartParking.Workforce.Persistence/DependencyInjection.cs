using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;
using SmartParking.Workforce.Persistence.Repositories;

namespace SmartParking.Workforce.Persistence;

/// <summary>
/// Registers the Workforce database and repositories.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the Workforce persistence services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">App configuration (connection string "WorkforceDb").</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWorkforcePersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("WorkforceDb")
            ?? "Server=localhost;Database=SmartParking_Workforce;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<WorkforceDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null)));

        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<ILotPositionRepository, LotPositionRepository>();
        services.AddScoped<IShiftAssignmentRepository, ShiftAssignmentRepository>();
        services.AddScoped<IShiftVacancyRepository, ShiftVacancyRepository>();
        services.AddScoped<IShiftReplacementLogRepository, ShiftReplacementLogRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<IAttendanceCorrectionRepository, AttendanceCorrectionRepository>();
        services.AddScoped<IAttendanceChangeLogRepository, AttendanceChangeLogRepository>();
        services.AddScoped<IAttendancePeriodLockRepository, AttendancePeriodLockRepository>();
        services.AddScoped<IFaceEnrollmentRepository, FaceEnrollmentRepository>();
        services.AddScoped<IPayrollRepository, PayrollRepository>();
        services.AddScoped<IStaffRequestRepository, StaffRequestRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }
}
