using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Infrastructure.Notifications;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Infrastructure.Storage;
using SmartParking.Vehicle.Infrastructure.Usage;
using SmartParking.Vehicle.Persistence;

namespace SmartParking.Vehicle.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers Vehicle infrastructure dependencies.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddVehicleInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Persistence services
        services.AddVehiclePersistence(configuration);

        // External services
        services.Configure<VisionServiceOptions>(configuration.GetSection(VisionServiceOptions.SectionName));
        services.AddHttpClient<IOcrService, VisionRegistrationClient>((sp, client) =>
        {
            var seconds = sp.GetRequiredService<IOptions<VisionServiceOptions>>().Value.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(seconds > 0 ? seconds : 30);
        });

        // Settings (BR-VEH-01 limit, Development seed owner)
        services.Configure<VehicleSettings>(configuration.GetSection(VehicleSettings.SectionName));
        services.AddScoped(sp => sp.GetRequiredService<IOptionsSnapshot<VehicleSettings>>().Value);

        // Vehicle images: private Supabase bucket (same SupabaseSettings as avatars)
        services.Configure<SupabaseVehicleStorageSettings>(configuration.GetSection(SupabaseVehicleStorageSettings.SectionName));
        services.AddHttpClient(SupabaseVehicleImageStorage.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<IVehicleImageStorage, SupabaseVehicleImageStorage>();

        // Vehicle usage (Booking / Parking session / Subscription not available yet)
        services.AddScoped<IVehicleUsageChecker, NoOpVehicleUsageChecker>();

        // Identity gRPC Client (:5101) & User lookup
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(GrpcChannel.ForAddress(identityGrpcUrl)));
        services.AddScoped<IUserLookupService, IdentityUserLookupService>();

        // Notification gRPC Client (:5109) & Notification sender
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(GrpcChannel.ForAddress(notificationGrpcUrl)));
        services.AddScoped<IVehicleNotificationSender, VehicleNotificationSender>();

        return services;
    }
}
