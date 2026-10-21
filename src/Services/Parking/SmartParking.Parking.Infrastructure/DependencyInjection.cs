using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Persistence;

namespace SmartParking.Parking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddParkingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistence services
        services.AddParkingPersistence(configuration);

        // Redis cache & external infrastructure if configured
        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrEmpty(redisConnectionString))
        {
            var redisOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
            redisOptions.AbortOnConnectFail = false;
            services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                StackExchange.Redis.ConnectionMultiplexer.Connect(redisOptions));
        }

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
