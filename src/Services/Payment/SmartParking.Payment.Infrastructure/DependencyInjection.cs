using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Infrastructure;

/// <summary>
/// Extension methods for registering Payment infrastructure services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds infrastructure dependencies including VNPAY options and service implementations.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured service collection.</returns>
    public static IServiceCollection AddPaymentInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<VnpaySettings>(options =>
        {
            configuration.GetSection(VnpaySettings.SectionName).Bind(options);

            // Fallback to environment variables if not set in section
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

        services.AddScoped<IVnpayService, VnpayService>();

        return services;
    }
}

