using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Application.Common.Behaviors;

namespace SmartParking.Parking.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddParkingApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<Features.Pricing.OccupancySurgeTracker>();

        return services;
    }
}
