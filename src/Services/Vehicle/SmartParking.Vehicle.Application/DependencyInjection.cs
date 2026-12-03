using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Behaviors;

namespace SmartParking.Vehicle.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddVehicleApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            // Without this behavior the FluentValidation validators never run
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);

        services.AddScoped<VehicleAccess>();

        return services;
    }
}
