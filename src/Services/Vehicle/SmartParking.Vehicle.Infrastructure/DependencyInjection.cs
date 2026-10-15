using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Repositories;
using SmartParking.Vehicle.Infrastructure.Services;

namespace SmartParking.Vehicle.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddVehicleInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("VehicleDb")
            ?? "Server=localhost;Database=SmartParking_Vehicle;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<VehicleDbContext>(options =>
            options.UseSqlServer(connectionString, b =>
                b.MigrationsAssembly(typeof(VehicleDbContext).Assembly.FullName)));

        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IVehicleCertificateRepository, VehicleCertificateRepository>();
        services.AddScoped<IOcrService, OcrService>();

        return services;
    }
}
