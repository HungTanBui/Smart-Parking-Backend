using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;
using SmartParking.Parking.Application.Common.Interfaces.Persistence;
using SmartParking.Parking.Persistence.Repositories.BaseRepository;

namespace SmartParking.Parking.Persistence;

public static class PersistenceDependencyInjection
{
    /// <summary>
    /// Registers the parking database context and persistence repositories.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddParkingPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<ParkingDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("ParkingDb"),
                sqlOptions =>
                {
                    sqlOptions.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName);
                    sqlOptions.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null);
                }));

        services.AddScoped(typeof(IRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IParkingLotRepository, ParkingLotRepository>();
        services.AddScoped<IParkingSlotRepository, ParkingSlotRepository>();
        services.AddScoped<IParkingFloorRepository, ParkingFloorRepository>();
        services.AddScoped<IParkingZoneRepository, ParkingZoneRepository>();
        services.AddScoped<ILotPricingRepository, LotPricingRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IStaffAssignmentRepository, Repositories.StaffAssignmentRepository>();
        services.AddScoped<IStaffAssignmentWriter, Repositories.StaffAssignmentWriter>();
        services.AddScoped<IShiftRepository, Repositories.ShiftRepository>();
        services.AddScoped<ILotPositionRepository, Repositories.LotPositionRepository>();
        services.AddScoped<IShiftAssignmentRepository, Repositories.ShiftAssignmentRepository>();
        services.AddScoped<IAttendanceRepository, Repositories.AttendanceRepository>();
        services.AddScoped<IAttendanceCorrectionRepository, Repositories.AttendanceCorrectionRepository>();
        services.AddScoped<IAttendanceChangeLogRepository, Repositories.AttendanceChangeLogRepository>();
        services.AddScoped<IAttendancePeriodLockRepository, Repositories.AttendancePeriodLockRepository>();
        services.AddScoped<IFaceEnrollmentRepository, Repositories.FaceEnrollmentRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
