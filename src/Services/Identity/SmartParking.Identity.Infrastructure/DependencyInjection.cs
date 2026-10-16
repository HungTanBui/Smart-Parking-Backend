using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Identity.Infrastructure.Persistence;
using SmartParking.Identity.Infrastructure.Persistence.Repositories;

namespace SmartParking.Identity.Infrastructure;

/// <summary>
/// Registers all Infrastructure services.
/// Called from Program.cs to keep startup clean.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // EF Core
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("IdentityDb"),
                b => b.MigrationsAssembly(typeof(IdentityDbContext).Assembly.FullName)));

        // Repositories
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();

        // Authentication
        services.Configure<SmartParking.Identity.Infrastructure.Authentication.JwtSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.JwtSettings.SectionName));
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IJwtProvider, SmartParking.Identity.Infrastructure.Authentication.JwtProvider>();
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IPasswordHasher, SmartParking.Identity.Infrastructure.Authentication.PasswordHasher>();

        // Google Sign-In (ID token validation)
        services.Configure<SmartParking.Identity.Infrastructure.Authentication.GoogleSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.GoogleSettings.SectionName));
        services.AddSingleton<SmartParking.Identity.Application.Interfaces.Auth.IGoogleTokenValidator, SmartParking.Identity.Infrastructure.Authentication.GoogleTokenValidator>();

        // Redis & Session Management
        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        var redisOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectRetry = 1;
        redisOptions.ConnectTimeout = 1000;
        redisOptions.SyncTimeout = 1000;
        redisOptions.AsyncTimeout = 1000;
        services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
            StackExchange.Redis.ConnectionMultiplexer.Connect(redisOptions));
        services.AddScoped<SmartParking.Identity.Application.Interfaces.Auth.IUserSessionService, SmartParking.Identity.Infrastructure.Authentication.UserSessionService>();
        services.AddScoped<SmartParking.Identity.Application.Interfaces.Auth.IVerificationCodeService, SmartParking.Identity.Infrastructure.Authentication.VerificationCodeService>();

        // Mail
        services.Configure<SmartParking.Identity.Infrastructure.Mail.MailSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Mail.MailSettings.SectionName));
        services.AddTransient<SmartParking.Identity.Application.Interfaces.Mail.IEmailService, SmartParking.Identity.Infrastructure.Mail.EmailService>();

        // Supabase Storage
        services.Configure<SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings>(
            configuration.GetSection(SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings.SectionName));
        services.AddHttpClient<SmartParking.Identity.Application.Interfaces.Storage.IStorageService, SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService>();

        // Background Services
        services.AddHostedService<SmartParking.Identity.Infrastructure.BackgroundServices.UnverifiedUserCleanupBackgroundService>();

        return services;
    }
}
