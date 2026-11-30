using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Grpc.Net.Client;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Identity;
using SmartParking.Parking.Infrastructure.Messaging.Mqtt;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Parking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddParkingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Redis cache & external infrastructure if configured.
        // TryAdd: keep the connection registered by AddSessionValidatedJwtBearer (short timeouts) when present.
        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrEmpty(redisConnectionString))
        {
            var redisOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
            redisOptions.AbortOnConnectFail = false;
            services.TryAddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                StackExchange.Redis.ConnectionMultiplexer.Connect(redisOptions));
        }

        // Distributed Lock Service (US-4.2 Anti Double-Booking)
        services.AddSingleton<IDistributedLockService, Services.RedisDistributedLockService>();

        services.Configure<MqttOptions>(configuration.GetSection(MqttOptions.SectionName));
        services.AddSingleton<MqttSensorService>();
        services.AddSingleton<IMqttSensorPublisher>(sp => sp.GetRequiredService<MqttSensorService>());
        services.AddSingleton<IMqttSensorSubscriber>(sp => sp.GetRequiredService<MqttSensorService>());

        services.AddScoped<ILotStatusChangedNotifier, NoOpLotStatusChangedNotifier>();

        // Staff names come from Identity over gRPC (internal network, :5101). One channel for the app's lifetime.
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(identityGrpcUrl, configuration, "Parking")));
        services.AddScoped<IStaffDirectory, IdentityStaffDirectory>();
        // Shifts and attendance live in the Workforce service (internal gRPC, :5110).
        var workforceGrpcUrl = configuration["GrpcServices:WorkforceUrl"] ?? "http://localhost:5110";
        services.AddSingleton(_ => new SmartParking.Shared.Grpc.Workforce.WorkforceGrpc.WorkforceGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(workforceGrpcUrl, configuration, "Parking")));
        services.AddScoped<IWorkforceGateway, Workforce.WorkforceGrpcGateway>();

        // Booking notifications go to Notification Service over gRPC (:5109); the channel connects lazily, so startup never waits on it.
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(notificationGrpcUrl, configuration, "Parking")));
        services.AddScoped<INotificationSender, NotificationGrpcSender>();

        // Booking live slot snapshots for dashboard reconciliation (:5108).
        var bookingGrpcUrl = configuration["GrpcServices:BookingUrl"] ?? "http://localhost:5108";
        services.AddSingleton(_ => new SmartParking.Shared.Grpc.Booking.BookingGrpc.BookingGrpcClient(GrpcChannel.ForAddress(bookingGrpcUrl)));
        services.AddScoped<ILotBookingSnapshotGateway, Services.BookingLotSnapshotGrpcGateway>();

        // Payment revenue aggregation & Excel reporting for lot dashboards (:5107).
        var paymentGrpcUrl = configuration["GrpcServices:PaymentUrl"] ?? "http://localhost:5107";
        services.AddSingleton(_ => new SmartParking.Shared.Grpc.Payment.PaymentGrpc.PaymentGrpcClient(
            GrpcChannel.ForAddress(paymentGrpcUrl, new GrpcChannelOptions { MaxReceiveMessageSize = 32 * 1024 * 1024 })));
        services.AddScoped<ILotRevenueGateway, Services.PaymentLotRevenueGrpcGateway>();
        services.AddSingleton<IDashboardExcelExporter, Services.ClosedXmlDashboardExcelExporter>();
        // Memory Cache cho ETA Geo-bucket
        services.AddMemoryCache();

        // Cấu hình Maps provider & HttpClient
        // Ưu tiên Goong (miễn phí) nếu có GoongMaps:ApiKey, ngược lại dùng Google Maps (hoặc Haversine fallback).
        services.Configure<ExternalServices.GoogleMaps.GoogleMapsOptions>(
            configuration.GetSection(ExternalServices.GoogleMaps.GoogleMapsOptions.SectionName));
        services.Configure<ExternalServices.GoongMaps.GoongMapsOptions>(
            configuration.GetSection(ExternalServices.GoongMaps.GoongMapsOptions.SectionName));

        var goongApiKey = configuration[$"{ExternalServices.GoongMaps.GoongMapsOptions.SectionName}:ApiKey"];
        if (!string.IsNullOrWhiteSpace(goongApiKey))
        {
            services.AddHttpClient<Application.Common.Interfaces.Services.ITravelEstimateService, ExternalServices.GoongMaps.GoongMapsService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
            });
        }
        else
        {
            services.AddHttpClient<Application.Common.Interfaces.Services.ITravelEstimateService, ExternalServices.GoogleMaps.GoogleMapsService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
            });
        }

        return services;
    }
}
