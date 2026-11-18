using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartParking.Parking.Application.Common.Behaviors;

namespace SmartParking.Parking.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Parking application handlers, validators, and shared application services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddParkingApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<Interfaces.ISensorTelemetryFeed, Features.Sensors.InMemorySensorTelemetryFeed>();
        services.AddScoped<Features.Pricing.OccupancySurgeTracker>();
        services.AddScoped<Common.Security.LotAccess>();

        return services;
    }
}
