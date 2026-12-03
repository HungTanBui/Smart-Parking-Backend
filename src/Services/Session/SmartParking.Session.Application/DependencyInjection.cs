using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartParking.Session.Application.Common.Behaviors;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Application.Features.Violations;

namespace SmartParking.Session.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddSessionApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<CheckoutSyncProcessor>();
        services.AddScoped<SessionOverstayMonitorProcessor>();
        services.AddScoped<OverstayRelocationProcessor>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
