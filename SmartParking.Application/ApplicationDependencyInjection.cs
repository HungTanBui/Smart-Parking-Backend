using Microsoft.Extensions.DependencyInjection;
using SmartParking.Application.Interfaces;
using SmartParking.Application.Services;

namespace SmartParking.Application;

public static class ApplicationDependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ICheckInService, CheckInService>();
        return services;
    }
}
