using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Repositories;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Infrastructure.Storage;
using SmartParking.Vehicle.Infrastructure.Usage;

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
