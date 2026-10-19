using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Infrastructure.Storage;
using SmartParking.Vehicle.Infrastructure.Usage;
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

        // Settings (BR-VEH-01 limit, Development seed owner)
        services.Configure<VehicleSettings>(configuration.GetSection(VehicleSettings.SectionName));
        services.AddScoped(sp => sp.GetRequiredService<IOptionsSnapshot<VehicleSettings>>().Value);

        // Vehicle images: private Supabase bucket (same SupabaseSettings as avatars)
        services.Configure<SupabaseVehicleStorageSettings>(configuration.GetSection(SupabaseVehicleStorageSettings.SectionName));
        services.AddHttpClient(SupabaseVehicleImageStorage.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<IVehicleImageStorage, SupabaseVehicleImageStorage>();

        // Vehicle usage (Booking / Parking session / Subscription not available yet)
        services.AddScoped<IVehicleUsageChecker, NoOpVehicleUsageChecker>();

        return services;
    }
}
