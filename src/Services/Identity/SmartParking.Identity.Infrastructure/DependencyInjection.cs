using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartParking.Identity.Infrastructure;

/// <summary>
/// Registers all Infrastructure & External services.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Authentication
        services.Configure<SmartParking.Identity.Infrastructure.Authentication.JwtSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.JwtSettings.SectionName));
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IJwtProvider, SmartParking.Identity.Infrastructure.Authentication.JwtProvider>();
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IPasswordHasher, SmartParking.Identity.Infrastructure.Authentication.PasswordHasher>();

        // Google Sign-In (ID token validation)
        services.Configure<SmartParking.Identity.Infrastructure.Authentication.GoogleSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.GoogleSettings.SectionName));
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IGoogleTokenValidator, SmartParking.Identity.Infrastructure.Authentication.GoogleTokenValidator>();

        // VNeID Sign-In (OpenID Connect; the mock provider is only exposed in Development, see VneidMockController)
        services.Configure<SmartParking.Identity.Infrastructure.Authentication.VneidSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.VneidSettings.SectionName));
        services.AddHttpClient<SmartParking.Identity.Application.Interfaces.Auth.IVneidClient, SmartParking.Identity.Infrastructure.Authentication.VneidOidcClient>(
            client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<SmartParking.Identity.Application.Interfaces.Auth.IVneidPendingStore, SmartParking.Identity.Infrastructure.Authentication.VneidPendingStore>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SmartParking.Identity.Infrastructure.Authentication.VneidMockProvider>();
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IVneidMockProvider>(sp =>
            sp.GetRequiredService<SmartParking.Identity.Infrastructure.Authentication.VneidMockProvider>());

        // Redis & Session Management
        services.Configure<SmartParking.Shared.Infrastructure.Authentication.SessionValidationOptions>(
            configuration.GetSection(SmartParking.Shared.Infrastructure.Authentication.SessionValidationOptions.SectionName));
        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        var redisOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectRetry = 1;
        redisOptions.ConnectTimeout = 1000;
        redisOptions.SyncTimeout = 1000;
        redisOptions.AsyncTimeout = 1000;
        services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
            StackExchange.Redis.ConnectionMultiplexer.Connect(redisOptions));
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IUserSessionService, SmartParking.Identity.Infrastructure.Authentication.UserSessionService>();
        services.AddScoped<SmartParking.Identity.Application.Interfaces.Auth.IVerificationCodeService, SmartParking.Identity.Infrastructure.Authentication.VerificationCodeService>();
        services.AddScoped<SmartParking.Identity.Application.Interfaces.Auth.IAccountLockoutService, SmartParking.Identity.Infrastructure.Authentication.AccountLockoutService>();

        // Mail
        services.Configure<SmartParking.Identity.Infrastructure.Mail.MailSettings>(options =>
        {
            configuration.GetSection(SmartParking.Identity.Infrastructure.Mail.MailSettings.SectionName).Bind(options);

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
        services.AddTransient<SmartParking.Identity.Application.Interfaces.Mail.IEmailService, SmartParking.Identity.Infrastructure.Mail.EmailService>();

        // Supabase Storage
        services.Configure<SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings.SectionName));
        services.AddHttpClient<SmartParking.Identity.Application.Interfaces.Storage.IStorageService, SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService>();

        // Background Services
        services.AddHostedService<SmartParking.Identity.Infrastructure.BackgroundServices.UnverifiedUserCleanupBackgroundService>();

        // Parking Service gRPC Client (:5102) & Staff Assignment Gateway
        var parkingGrpcUrl = configuration["GrpcServices:ParkingUrl"] ?? "http://localhost:5102";
        services.AddSingleton(_ =>
        {
            var channel = SmartParking.Shared.Grpc.Security.InternalGrpcChannelFactory.CreateChannel(parkingGrpcUrl);
            return new SmartParking.Shared.Grpc.ParkingLot.ParkingLotGrpc.ParkingLotGrpcClient(channel);
        });
        services.AddScoped<SmartParking.Identity.Application.Common.Interfaces.IStaffAssignmentGrpcGateway, SmartParking.Identity.Infrastructure.GrpcClients.StaffAssignmentGrpcGateway>();

        // Vehicle Service gRPC Client (:5103): VNeID login adds the citizen's own vehicles
        var vehicleGrpcUrl = configuration["GrpcServices:VehicleUrl"] ?? "http://localhost:5103";
        services.AddSingleton(_ => new Lazy<SmartParking.Shared.Grpc.Vehicle.VehicleGrpc.VehicleGrpcClient>(() =>
            new SmartParking.Shared.Grpc.Vehicle.VehicleGrpc.VehicleGrpcClient(
                SmartParking.Shared.Grpc.Security.InternalGrpcChannelFactory.CreateChannel(vehicleGrpcUrl))));
        services.AddScoped<SmartParking.Identity.Application.Common.Interfaces.IVehicleSyncGateway, SmartParking.Identity.Infrastructure.GrpcClients.VehicleSyncGrpcGateway>();

        return services;
    }

    // Backward compatibility alias
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        => services.AddInfrastructureServices(configuration);
}
