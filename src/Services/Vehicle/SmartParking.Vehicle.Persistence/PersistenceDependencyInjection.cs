using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Repositories;
using SmartParking.Vehicle.Application.Common.Interfaces.Persistence;
using SmartParking.Vehicle.Persistence.Repositories.BaseRepository;
using SmartParking.Vehicle.Persistence.Repositories;

namespace SmartParking.Vehicle.Persistence;

public static class PersistenceDependencyInjection
{
    public static IServiceCollection AddVehiclePersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("VehicleDb")
            ?? "Server=localhost;Database=SmartParking_Vehicle;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<VehicleDbContext>(options =>
            options.UseSqlServer(connectionString, b =>
                b.MigrationsAssembly(typeof(VehicleDbContext).Assembly.FullName)));

        services.AddScoped(typeof(IRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IVehicleCertificateRepository, VehicleCertificateRepository>();
        services.AddScoped<IVehicleShareRepository, VehicleShareRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
