using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Infrastructure.Email;
using SmartParking.Notification.Infrastructure.Identity;
using SmartParking.Notification.Infrastructure.Mail;
using SmartParking.Notification.Infrastructure.Push;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Notification.Infrastructure;

/// <summary>
/// Registers the Notification Infrastructure layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds SMTP, the Identity gRPC client and the background email queue, plus the retention job.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddNotificationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MailSettings>(options =>
        {
            configuration.GetSection(MailSettings.SectionName).Bind(options);

            var envSenderEmail = new[]
            {
                Environment.GetEnvironmentVariable("MAIL_SENDER_EMAIL"),
                Environment.GetEnvironmentVariable("MailSettings__SenderEmail"),
                configuration["MAIL_SENDER_EMAIL"],
                configuration["MailSettings:SenderEmail"]
            }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            if (!string.IsNullOrWhiteSpace(envSenderEmail))
                options.SenderEmail = envSenderEmail.Trim();

            var envPassword = new[]
            {
                Environment.GetEnvironmentVariable("MAIL_PASSWORD"),
                Environment.GetEnvironmentVariable("MailSettings__Password"),
                configuration["MAIL_PASSWORD"],
                configuration["MailSettings:Password"]
            }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            if (!string.IsNullOrWhiteSpace(envPassword))
                options.Password = envPassword.Replace(" ", "").Trim();

            var envSenderName = new[]
            {
                Environment.GetEnvironmentVariable("MAIL_SENDER_NAME"),
                Environment.GetEnvironmentVariable("MailSettings__SenderName"),
                configuration["MAIL_SENDER_NAME"],
                configuration["MailSettings:SenderName"]
            }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            if (!string.IsNullOrWhiteSpace(envSenderName))
                options.SenderName = envSenderName.Trim();
        });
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

        services.Configure<PushSettings>(options =>
        {
            configuration.GetSection(PushSettings.SectionName).Bind(options);

            var envEnabled = FirstNonEmpty(
                Environment.GetEnvironmentVariable("WEB_PUSH_ENABLED"),
                configuration["WEB_PUSH_ENABLED"],
                configuration["PushSettings:WebPushEnabled"]);
            if (bool.TryParse(envEnabled, out var enabled))
            {
                options.WebPushEnabled = enabled;
            }

            var envSubject = FirstNonEmpty(
                Environment.GetEnvironmentVariable("VAPID_SUBJECT"),
                configuration["VAPID_SUBJECT"],
                configuration["PushSettings:VapidSubject"]);
            if (!string.IsNullOrWhiteSpace(envSubject))
            {
                options.VapidSubject = envSubject.Trim();
            }

            var envPublic = FirstNonEmpty(
                Environment.GetEnvironmentVariable("VAPID_PUBLIC_KEY"),
                configuration["VAPID_PUBLIC_KEY"],
                configuration["PushSettings:VapidPublicKey"]);
            if (!string.IsNullOrWhiteSpace(envPublic))
            {
                options.VapidPublicKey = envPublic.Trim();
            }

            var envPrivate = FirstNonEmpty(
                Environment.GetEnvironmentVariable("VAPID_PRIVATE_KEY"),
                configuration["VAPID_PRIVATE_KEY"],
                configuration["PushSettings:VapidPrivateKey"]);
            if (!string.IsNullOrWhiteSpace(envPrivate))
            {
                options.VapidPrivateKey = envPrivate.Trim();
            }
        });
        services.AddSingleton<PushConfigurationProvider>();
        services.AddSingleton<IPushConfigProvider>(sp => sp.GetRequiredService<PushConfigurationProvider>());
        services.AddHttpClient<WebPushVapidSender>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddTransient<IPushSender>(sp => sp.GetRequiredService<WebPushVapidSender>());
        services.AddSingleton<NotificationPushQueue>();
        services.AddSingleton<INotificationPushQueue>(sp => sp.GetRequiredService<NotificationPushQueue>());
        services.AddScoped<NotificationPushDelivery>();
        services.AddHostedService<NotificationPushWorker>();

        return services;
    }

    private static string? FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
}
