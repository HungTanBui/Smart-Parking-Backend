using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Persistence;

namespace SmartParking.Vehicle.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddVehicleInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Persistence services
        services.AddVehiclePersistence(configuration);

        // External services
        services.AddScoped<IOcrService, OcrService>();

        return services;
    }
}
