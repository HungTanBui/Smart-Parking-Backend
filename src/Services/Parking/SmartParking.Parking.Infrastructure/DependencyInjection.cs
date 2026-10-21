using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Parking.Persistence;

namespace SmartParking.Parking.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddParkingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Persistence services
        services.AddParkingPersistence(configuration);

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

        services.AddScoped<ILotStatusChangedNotifier, NoOpLotStatusChangedNotifier>();

        return services;
    }
}
