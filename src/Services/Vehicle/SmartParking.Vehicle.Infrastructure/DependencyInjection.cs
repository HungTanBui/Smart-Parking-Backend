using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.Payment;
using SmartParking.Shared.Grpc.Security;
using SmartParking.Shared.Grpc.Session;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Infrastructure.Notifications;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Infrastructure.Storage;
using SmartParking.Vehicle.Infrastructure.Usage;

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

        // Session (:5104) & Booking (:5108) gRPC Clients + Vehicle usage checker
        var sessionGrpcUrl = configuration["GrpcServices:SessionUrl"] ?? "http://localhost:5104";
        services.AddSingleton(_ => new SessionGrpc.SessionGrpcClient(GrpcChannel.ForAddress(sessionGrpcUrl)));
        var bookingGrpcUrl = configuration["GrpcServices:BookingUrl"] ?? "http://localhost:5108";
        services.AddSingleton(_ => new BookingGrpc.BookingGrpcClient(GrpcChannel.ForAddress(bookingGrpcUrl)));
        services.AddScoped<IVehicleUsageChecker, GrpcVehicleUsageChecker>();

        // Identity gRPC Client (:5101) & User lookup
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(GrpcChannel.ForAddress(identityGrpcUrl)));
        services.AddScoped<IUserLookupService, IdentityUserLookupService>();

        // Notification gRPC Client (:5109) & Notification sender
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(GrpcChannel.ForAddress(notificationGrpcUrl)));
        services.AddScoped<IVehicleNotificationSender, VehicleNotificationSender>();

        var paymentGrpcUrl = configuration["GrpcServices:PaymentUrl"] ?? "http://localhost:5107";
        services.AddSingleton(_ => new PaymentGrpc.PaymentGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(paymentGrpcUrl, configuration, "Vehicle")));
        services.AddScoped<IVehicleAutoPaymentAuthorization, VehicleAutoPaymentGrpcGateway>();

        return services;
    }
}
