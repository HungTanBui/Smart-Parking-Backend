using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Workforce.Application.Common.Behaviors;

namespace SmartParking.Workforce.Application;

/// <summary>
/// Registers the Workforce use cases (MediatR handlers) and their validators.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the Workforce application services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWorkforceApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<Features.Payroll.PayrollRunner>();
        return services;
    }
}
