using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Infrastructure.Email;
using SmartParking.Notification.Infrastructure.Identity;
using SmartParking.Notification.Infrastructure.Mail;
using SmartParking.Notification.Persistence;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Infrastructure.Messaging;

namespace SmartParking.Notification.Infrastructure;

/// <summary>
/// Registers the Notification Infrastructure layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds persistence, SMTP, the Identity gRPC client and the background email queue, plus the retention job.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddNotificationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddNotificationPersistence(configuration);

        services.Configure<MailSettings>(configuration.GetSection(MailSettings.SectionName));
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ => new IdentityGrpc.IdentityGrpcClient(GrpcChannel.ForAddress(identityGrpcUrl)));
        services.AddScoped<IRecipientDirectory, IdentityRecipientDirectory>();

        services.AddSingleton<NotificationEmailQueue>();
        services.AddSingleton<INotificationEmailQueue>(sp => sp.GetRequiredService<NotificationEmailQueue>());
        services.AddScoped<NotificationEmailDelivery>();
        services.AddHostedService<NotificationEmailWorker>();
        services.AddScoped<NotificationMaintenance>();
        services.AddHostedService<NotificationRetentionWorker>();

        // Other services ask for notifications over the bus too (ADR-001); DedupKey makes redelivery harmless.
        services.AddSmartParkingBus(configuration, x =>
        {
            x.AddConsumer<Messaging.SendNotificationRequestedConsumer>();
            x.AddConsumer<Messaging.BookingRefundedConsumer>();
        });

        return services;
    }
}
