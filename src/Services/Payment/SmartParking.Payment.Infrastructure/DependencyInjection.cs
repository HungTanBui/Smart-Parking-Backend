using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Common.Settings;
using Grpc.Net.Client;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Infrastructure.BackgroundServices;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Consumers;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Payment.Infrastructure;

/// <summary>
/// Extension methods for registering Payment infrastructure services and MassTransit message bus.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds infrastructure dependencies including VNPAY options, PayOS options, service implementations,
    /// and MassTransit configuration according to Microsoft Clean Architecture best practices.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured service collection.</returns>
    public static IServiceCollection AddPaymentInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configureOutbox = null)
    {
        services.Configure<VnpaySettings>(options =>
        {
            configuration.GetSection(VnpaySettings.SectionName).Bind(options);

            var envTmnCode = configuration["VNPAY_TMN_CODE"] ?? Environment.GetEnvironmentVariable("VNPAY_TMN_CODE");
            if (!string.IsNullOrWhiteSpace(envTmnCode)) options.TmnCode = envTmnCode;

            var envHashSecret = configuration["VNPAY_HASH_SECRET"] ?? Environment.GetEnvironmentVariable("VNPAY_HASH_SECRET");
            if (!string.IsNullOrWhiteSpace(envHashSecret)) options.HashSecret = envHashSecret;

            var envBaseUrl = configuration["VNPAY_BASE_URL"] ?? Environment.GetEnvironmentVariable("VNPAY_BASE_URL");
            if (!string.IsNullOrWhiteSpace(envBaseUrl)) options.BaseUrl = envBaseUrl;

            var envReturnUrl = configuration["VNPAY_RETURN_URL"] ?? Environment.GetEnvironmentVariable("VNPAY_RETURN_URL");
            if (!string.IsNullOrWhiteSpace(envReturnUrl)) options.ReturnUrl = envReturnUrl;

            var envVersion = configuration["VNPAY_VERSION"] ?? Environment.GetEnvironmentVariable("VNPAY_VERSION");
            if (!string.IsNullOrWhiteSpace(envVersion)) options.Version = envVersion;

            var envCommand = configuration["VNPAY_COMMAND"] ?? Environment.GetEnvironmentVariable("VNPAY_COMMAND");
            if (!string.IsNullOrWhiteSpace(envCommand)) options.Command = envCommand;

            var envCurrCode = configuration["VNPAY_CURR_CODE"] ?? Environment.GetEnvironmentVariable("VNPAY_CURR_CODE");
            if (!string.IsNullOrWhiteSpace(envCurrCode)) options.CurrCode = envCurrCode;

            var envLocale = configuration["VNPAY_LOCALE"] ?? Environment.GetEnvironmentVariable("VNPAY_LOCALE");
            if (!string.IsNullOrWhiteSpace(envLocale)) options.Locale = envLocale;
        });

        services.Configure<PayosSettings>(options =>
        {
            configuration.GetSection(PayosSettings.SectionName).Bind(options);

            var envClientId = configuration["PAYOS_CLIENT_ID"] ?? Environment.GetEnvironmentVariable("PAYOS_CLIENT_ID");
            if (!string.IsNullOrWhiteSpace(envClientId)) options.ClientId = envClientId;

            var envApiKey = configuration["PAYOS_API_KEY"] ?? Environment.GetEnvironmentVariable("PAYOS_API_KEY");
            if (!string.IsNullOrWhiteSpace(envApiKey)) options.ApiKey = envApiKey;

            var envChecksumKey = configuration["PAYOS_CHECKSUM_KEY"] ?? Environment.GetEnvironmentVariable("PAYOS_CHECKSUM_KEY");
            if (!string.IsNullOrWhiteSpace(envChecksumKey)) options.ChecksumKey = envChecksumKey;

            var envReturnUrl = configuration["PAYOS_RETURN_URL"] ?? Environment.GetEnvironmentVariable("PAYOS_RETURN_URL");
            if (!string.IsNullOrWhiteSpace(envReturnUrl)) options.ReturnUrl = envReturnUrl;

            var envCancelUrl = configuration["PAYOS_CANCEL_URL"] ?? Environment.GetEnvironmentVariable("PAYOS_CANCEL_URL");
            if (!string.IsNullOrWhiteSpace(envCancelUrl)) options.CancelUrl = envCancelUrl;
        });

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
        services.Configure<VatInvoiceSettings>(configuration.GetSection(VatInvoiceSettings.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<VatInvoiceSettings>>().Value);

        var debtReminderOptions = new DebtReminderOptions();
        configuration.GetSection(DebtReminderOptions.SectionName).Bind(debtReminderOptions);

        var envDebtReminderEnabled = configuration["DEBT_REMINDER_ENABLED"] ?? Environment.GetEnvironmentVariable("DEBT_REMINDER_ENABLED");
        if (bool.TryParse(envDebtReminderEnabled, out var parsedEnabled))
        {
            debtReminderOptions.Enabled = parsedEnabled;
        }

        var envDebtReminderPollMinutes = configuration["DEBT_REMINDER_POLL_MINUTES"] ?? Environment.GetEnvironmentVariable("DEBT_REMINDER_POLL_MINUTES");
        if (int.TryParse(envDebtReminderPollMinutes, out var parsedPollMinutes) && parsedPollMinutes > 0)
        {
            debtReminderOptions.PollIntervalMinutes = parsedPollMinutes;
        }

        services.AddSingleton(debtReminderOptions);
        services.AddSingleton(Options.Create(debtReminderOptions));

        services.AddScoped<IVnpayService, VnpayService>();
        services.AddScoped<IPayosService, PayosService>();
        services.AddSingleton<IPinHasher, PinHasher>();
        services.AddSingleton<IWalletOtpService, WalletOtpService>();
        services.AddScoped<IWalletEmailService, WalletEmailService>();
        services.AddScoped<IWalletSmsService, WalletSmsService>();
        services.AddSingleton<IWalletQrService, WalletQrService>();
        // Factory registration: the policy also has a test-only constructor, which makes DI activation ambiguous.
        services.AddSingleton<IReturnUrlPolicy>(sp => new ReturnUrlPolicy(sp.GetRequiredService<IConfiguration>()));

        // Receipt & Electronic VAT Invoice Services
        services.AddSingleton<INumberToWordsConverter, VietnameseNumberToWordsConverter>();
        services.AddScoped<IReceiptHtmlRenderer, ReceiptHtmlRenderer>();
        services.AddScoped<IVatInvoiceHtmlRenderer, VatInvoiceHtmlRenderer>();
        services.AddScoped<IVatInvoiceEmailService, VatInvoiceEmailService>();

        // gRPC Client to Booking Service (:5108)
        var bookingGrpcUrl = configuration["GrpcServices:BookingUrl"] ?? "http://localhost:5108";
        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(bookingGrpcUrl, configuration, "Payment");
            return new SmartParking.Shared.Grpc.Booking.BookingGrpc.BookingGrpcClient(invoker);
        });

        // gRPC Client to Parking Service (:5102)
        var parkingGrpcUrl = configuration["GrpcServices:ParkingUrl"] ?? "http://localhost:5102";
        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(parkingGrpcUrl, configuration, "Payment");
            return new ParkingLotGrpc.ParkingLotGrpcClient(invoker);
        });

        // gRPC Client to Session Service (:5104)
        var sessionGrpcUrl = configuration["GrpcServices:SessionUrl"] ?? "http://localhost:5104";
        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(sessionGrpcUrl, configuration, "Payment");
            return new SmartParking.Shared.Grpc.Session.SessionGrpc.SessionGrpcClient(invoker);
        });

        // gRPC Client to Identity Service (:5101)
        var identityGrpcUrl = configuration["GrpcServices:IdentityUrl"] ?? "http://localhost:5101";
        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(identityGrpcUrl, configuration, "Payment");
            return new IdentityGrpc.IdentityGrpcClient(invoker);
        });

        // gRPC Client to Notification Service (:5109)
        var notificationGrpcUrl = configuration["GrpcServices:NotificationUrl"] ?? "http://localhost:5109";
        services.AddSingleton(_ =>
        {
            var invoker = InternalGrpcChannelFactory.CreateCallInvoker(notificationGrpcUrl, configuration, "Payment");
            return new NotificationGrpc.NotificationGrpcClient(invoker);
        });

        services.AddScoped<IBookingServiceGateway, BookingServiceGateway>();
        services.AddScoped<IParkingLotGateway, ParkingLotGateway>();
        services.AddScoped<ISessionGateway, SessionGateway>();
        services.AddScoped<IUserContactGateway, UserContactGateway>();
        services.AddScoped<INotificationSender, NotificationGrpcSender>();
        services.AddScoped<IPaymentEventPublisher, MassTransitPaymentEventPublisher>();
        services.AddScoped<IReservationRefundService, ReservationRefundService>();

        // ============ MASSTRANSIT CONFIGURATION (MICROSOFT PATTERN) ============
        var brokerSettings = configuration
            .GetSection(MessageBrokerSettings.SectionName)
            .Get<MessageBrokerSettings>() ?? new MessageBrokerSettings();

        // Check environment variable override
        var envBrokerProvider = configuration["MESSAGE_BROKER_PROVIDER"] ?? Environment.GetEnvironmentVariable("MESSAGE_BROKER_PROVIDER");
        if (!string.IsNullOrWhiteSpace(envBrokerProvider))
        {
            brokerSettings.Provider = envBrokerProvider;
        }

        var envRabbitHost = configuration["RABBITMQ_HOST"] ?? Environment.GetEnvironmentVariable("RABBITMQ_HOST");
        if (!string.IsNullOrWhiteSpace(envRabbitHost))
        {
            brokerSettings.Host = envRabbitHost;
        }

        services.Configure<MessageBrokerSettings>(configuration.GetSection(MessageBrokerSettings.SectionName));

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();

            x.AddConsumer<ProcessPaymentWebhookConsumer>();
            x.AddConsumer<ProcessPaymentWebhookFaultConsumer>();
            x.AddConsumer<ReservationRefundRequestedConsumer>();

            if (string.Equals(brokerSettings.Provider, "RabbitMQ", StringComparison.OrdinalIgnoreCase))
            {
                // The outbox needs SQL Server, so it is only wired for the real broker; in-memory runs stay as before.
                configureOutbox?.Invoke(x);
                x.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(brokerSettings.Host, brokerSettings.Port, brokerSettings.VirtualHost, h =>
                    {
                        h.Username(brokerSettings.Username);
                        h.Password(brokerSettings.Password);
                    });

                    cfg.UseMessageRetry(r => r.Incremental(
                        brokerSettings.RetryLimit,
                        TimeSpan.FromSeconds(brokerSettings.InitialIntervalSeconds),
                        TimeSpan.FromSeconds(brokerSettings.IntervalIncrementSeconds)));

                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                // In-Memory transport for local development and tests without requiring external RabbitMQ
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.UseMessageRetry(r => r.Incremental(
                        brokerSettings.RetryLimit,
                        TimeSpan.FromSeconds(brokerSettings.InitialIntervalSeconds),
                        TimeSpan.FromSeconds(brokerSettings.IntervalIncrementSeconds)));

                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        // Background worker checking for expired transactions (> 15 minutes)
        services.AddHostedService<PaymentExpirationWorker>();
        services.AddHostedService<WalletBookingReconciliationWorker>();
        if (debtReminderOptions.Enabled)
        {
            services.AddHostedService<DebtReminderWorker>();
        }

        return services;
    }
}
