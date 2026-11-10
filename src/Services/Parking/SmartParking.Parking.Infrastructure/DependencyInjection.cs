using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Grpc.Net.Client;
using MassTransit;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Identity;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Persistence;
using SmartParking.Shared.Infrastructure.Messaging;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Parking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddParkingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistence services
        services.AddParkingPersistence(configuration);

        // Reservation lifecycle events go out through an EF outbox in the Parking database (ADR-001).
        // The booking payment saga keeps its state in the same database, so saga changes and the messages
        // it publishes commit together.
        services.AddSmartParkingBus(configuration, x =>
        {
            x.AddSagaStateMachine<Sagas.BookingPaymentStateMachine, Persistence.Sagas.BookingPaymentState>()
                .EntityFrameworkRepository(r =>
                {
                    r.ConcurrencyMode = ConcurrencyMode.Optimistic;
                    r.ExistingDbContext<ParkingDbContext>();
                    r.UseSqlServer();
                });
            x.AddConsumer<Sagas.ConfirmPaidReservationConsumer, Sagas.ConfirmPaidReservationConsumerDefinition>();

            x.AddEntityFrameworkOutbox<ParkingDbContext>(o =>
            {
                o.UseSqlServer();
                o.UseBusOutbox();
            });
            x.AddConfigureEndpointsCallback((context, name, endpoint) =>
            {
                // Retry is added before the outbox so each attempt gets its own transaction and DbContext
                // (a retry inside the outbox would reuse stale tracked entities and hold the transaction open).
                if (name == Sagas.ConfirmPaidReservationConsumerDefinition.QueueName)
                {
                    endpoint.UseMessageRetry(r => r.Intervals(Sagas.ConfirmPaidReservationConsumerDefinition.RetryIntervals));
                }
                endpoint.UseEntityFrameworkOutbox<ParkingDbContext>(context);
            });
        });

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

        services.AddScoped<ILotStatusChangedNotifier, NoOpLotStatusChangedNotifier>();

        // Staff names come from Identity over gRPC (internal network, :5101). One channel for the app's lifetime.
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(GrpcChannel.ForAddress(identityGrpcUrl)));
        services.AddScoped<IStaffDirectory, IdentityStaffDirectory>();
        // Face check at clock-in/out + face enrollment (vision-service). Templates / photos are AES-GCM encrypted.
        services.Configure<Face.VisionFaceOptions>(configuration.GetSection(Face.VisionFaceOptions.SectionName));
        services.Configure<Face.FaceTemplateOptions>(configuration.GetSection(Face.FaceTemplateOptions.SectionName));
        services.AddSingleton<IFaceTemplateProtector, Face.AesGcmFaceTemplateProtector>();
        services.AddHttpClient<IVisionFaceClient, Face.VisionFaceClient>(client =>
            client.Timeout = TimeSpan.FromSeconds(configuration.GetValue<int?>("VisionService:TimeoutSeconds") ?? 10));
        services.TryAddScoped<IFaceVerifier, Application.Features.FaceEnrollment.VisionFaceVerifier>();

        // Whether a reservation is paid comes from Payment over gRPC (:5107), never from the browser.
        var paymentGrpcUrl = configuration["GrpcServices:PaymentUrl"] ?? "http://localhost:5107";
        services.AddSingleton(_ => new PaymentGrpc.PaymentGrpcClient(GrpcChannel.ForAddress(paymentGrpcUrl)));
        services.AddScoped<IPaymentStatusClient, Payment.PaymentStatusGrpcClient>();

        // Booking notifications go to Notification Service over gRPC (:5109); the channel connects lazily, so startup never waits on it.
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(GrpcChannel.ForAddress(notificationGrpcUrl)));
        // Booking notifications travel over the bus (ADR-001). NotificationGrpcSender is kept as a fallback to switch back to.
        services.AddScoped<INotificationSender, NotificationBusSender>();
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
