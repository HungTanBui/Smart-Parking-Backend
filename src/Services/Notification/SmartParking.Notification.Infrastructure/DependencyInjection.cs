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

        return services;
    }
}
