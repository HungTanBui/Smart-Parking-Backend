using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Workforce.Application.Common.Security;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Features.StaffAttendance;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Infrastructure.BackgroundServices;
using SmartParking.Workforce.Infrastructure.Face;
using SmartParking.Workforce.Infrastructure.GrpcClients;
using SmartParking.Workforce.Infrastructure.Identity;
using SmartParking.Workforce.Infrastructure.Notifications;

namespace SmartParking.Workforce.Infrastructure;

/// <summary>
/// Registers the Workforce infrastructure: gRPC clients for Parking and Identity, the Vision face client and settings.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the Workforce infrastructure services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">App configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWorkforceInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Lots and lot staff come from Parking over gRPC (internal network). One channel per service for the app's lifetime.
        var parkingGrpcUrl = configuration["GrpcServices:ParkingUrl"] ?? "http://localhost:5102";
        services.AddSingleton(_ => new ParkingLotGrpc.ParkingLotGrpcClient(GrpcChannel.ForAddress(parkingGrpcUrl)));
        services.AddScoped<IParkingLotGateway, ParkingLotGrpcGateway>();
        services.AddScoped<LotAccess>();

        // Staff names come from Identity over gRPC.
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(GrpcChannel.ForAddress(identityGrpcUrl)));
        services.AddScoped<IStaffDirectory, IdentityStaffDirectory>();

        // Staff and manager shift notifications go to Notification Service over gRPC (:5109).
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(GrpcChannel.ForAddress(notificationGrpcUrl)));
        services.AddScoped<INotificationSender, NotificationGrpcSender>();

        // Periodic absence alerts for unclocked-in shifts.
        services.Configure<AbsenceAlertOptions>(configuration.GetSection(AbsenceAlertOptions.SectionName));
        services.AddHostedService<AbsenceAlertService>();

        // Face check at clock-in/out and face enrollment (vision-service). Templates are AES-GCM encrypted.
        services.Configure<VisionFaceOptions>(configuration.GetSection(VisionFaceOptions.SectionName));
        services.Configure<FaceTemplateOptions>(configuration.GetSection(FaceTemplateOptions.SectionName));
        services.AddSingleton<IFaceTemplateProtector, AesGcmFaceTemplateProtector>();
        services.AddHttpClient<IVisionFaceClient, VisionFaceClient>(client =>
            client.Timeout = TimeSpan.FromSeconds(configuration.GetValue<int?>("VisionService:TimeoutSeconds") ?? 10));
        services.TryAddScoped<IFaceVerifier, VisionFaceVerifier>();

        // Clock-in/out geofence (300 m around the lot): off unless Attendance:GeofenceEnabled=true.
        services.AddSingleton(new AttendanceSettings(configuration.GetValue("Attendance:GeofenceEnabled", false)));
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
