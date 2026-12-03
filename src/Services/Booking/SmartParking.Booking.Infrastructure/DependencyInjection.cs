using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Shared.Grpc.Session;
using SmartParking.Booking.Infrastructure.Messaging;
using Grpc.Net.Client;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Infrastructure.Consumers;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Booking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Payment;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Booking.Infrastructure;

/// <summary>
/// Registers Infrastructure layer dependencies for the Booking microservice.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, gRPC clients, and external notification gateways.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="configureOutbox">Optional transactional outbox registration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddBookingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configureOutbox = null)
    {
        // Booking switches and subscription quota/reminder settings
        var requirePolicyConsent = configuration[$"{BookingOptions.SectionName}:{nameof(BookingOptions.RequirePolicyConsent)}"];
        var maxCapRaw = configuration[$"{BookingOptions.SectionName}:{nameof(BookingOptions.MaxLotCapacityPercent)}"];
        var reminderDaysRaw = configuration[$"{BookingOptions.SectionName}:{nameof(BookingOptions.ExpiringReminderDaysBefore)}"];
        var reminderIntervalRaw = configuration[$"{BookingOptions.SectionName}:{nameof(BookingOptions.ExpiringReminderIntervalMinutes)}"];

        services.AddSingleton(new BookingOptions
        {
            RequirePolicyConsent = !bool.TryParse(requirePolicyConsent, out var required) || required,
            MaxLotCapacityPercent = int.TryParse(maxCapRaw, out var cap) && cap is >= 1 and <= 100
                ? cap
                : BookingOptions.DefaultMaxLotCapacityPercent,
            ExpiringReminderDaysBefore = int.TryParse(reminderDaysRaw, out var days) && days > 0
                ? days
                : BookingOptions.DefaultExpiringReminderDaysBefore,
            ExpiringReminderIntervalMinutes = int.TryParse(reminderIntervalRaw, out var mins) && mins > 0
                ? mins
                : BookingOptions.DefaultExpiringReminderIntervalMinutes
        });

        // Parking gRPC client (:5002 / :5102)
        var parkingGrpcUrl = configuration["GrpcServices:ParkingUrl"] ?? "http://localhost:5002";
        services.AddSingleton(_ => new ParkingLotGrpc.ParkingLotGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(parkingGrpcUrl, configuration, "Booking")));
        services.AddScoped<IParkingSlotGateway, ParkingSlotGateway>();

        // Payment gRPC client (:5107)
        var paymentGrpcUrl = configuration["GrpcServices:PaymentUrl"] ?? "http://localhost:5107";
        services.AddSingleton(_ => new PaymentGrpc.PaymentGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(paymentGrpcUrl, configuration, "Booking")));
        services.AddScoped<IPaymentStatusClient, PaymentStatusGrpcClient>();

        // Vehicle gRPC client (:5103), for plate ownership checks
        var vehicleGrpcUrl = configuration["GrpcServices:VehicleUrl"] ?? "http://localhost:5103";
        services.AddSingleton(_ => new VehicleGrpc.VehicleGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(vehicleGrpcUrl, configuration, "Booking")));
        services.AddScoped<IVehicleOwnershipClient, VehicleOwnershipGrpcClient>();

        var sessionGrpcUrl = configuration["GrpcServices:SessionUrl"]
            ?? throw new InvalidOperationException("GrpcServices:SessionUrl is required.");
        services.AddSingleton(_ => new SessionGrpc.SessionGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(sessionGrpcUrl, configuration, "Booking")));
        services.AddScoped<ISessionActivityClient, SessionActivityGrpcClient>();

        // Notification gRPC client (:5109)
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ => new NotificationGrpc.NotificationGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(notificationGrpcUrl, configuration, "Booking")));
        services.AddScoped<INotificationSender, NotificationGrpcSender>();

        // Identity gRPC client (:5101), for booker contact details in reservation detail modals
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(
            InternalGrpcChannelFactory.CreateCallInvoker(identityGrpcUrl, configuration, "Booking")));
        services.AddScoped<ICustomerProfileClient, IdentityCustomerProfileGrpcClient>();
        services.AddScoped<IBookingEventPublisher, MassTransitBookingEventPublisher>();

        var provider = configuration["MESSAGE_BROKER_PROVIDER"]
            ?? Environment.GetEnvironmentVariable("MESSAGE_BROKER_PROVIDER")
            ?? configuration["MessageBroker:Provider"]
            ?? "InMemory";
        var rabbitHost = configuration["RABBITMQ_HOST"]
            ?? Environment.GetEnvironmentVariable("RABBITMQ_HOST")
            ?? configuration["MessageBroker:Host"]
            ?? "localhost";
        var rabbitUser = configuration["MessageBroker:Username"] ?? "guest";
        var rabbitPass = configuration["MessageBroker:Password"] ?? "guest";

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();
            x.AddConsumer<PaymentSucceededReservationConsumer>();
            x.AddConsumer<PaymentExpiredReservationConsumer>();

            if (string.Equals(provider, "RabbitMQ", StringComparison.OrdinalIgnoreCase))
            {
                // The outbox needs SQL Server, so it is only wired for the real broker; in-memory runs stay as before.
                configureOutbox?.Invoke(x);
                x.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(rabbitHost, "/", h =>
                    {
                        h.Username(rabbitUser);
                        h.Password(rabbitPass);
                    });
                    // A transient Booking/Payment outage must not drop a payment or refund message into _error.
                    cfg.UseMessageRetry(r => r.Incremental(5, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)));
                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                x.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
            }
        });

        return services;
    }
}
