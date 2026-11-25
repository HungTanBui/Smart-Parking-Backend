using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Booking.Application.Common.Behaviors;
using SmartParking.Booking.Application.Common.Security;

namespace SmartParking.Booking.Application;

/// <summary>
/// Registers Application layer dependencies for the Booking microservice.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds application services including MediatR handlers and FluentValidation validators.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddBookingApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            // Without this the validators below were registered but never run.
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<LotAccess>();

        return services;
    }
}
