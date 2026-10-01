using Microsoft.Extensions.DependencyInjection;

namespace SmartParking.Persistence;

public static class PersistenceDependencyInjection
{
    public static IServiceCollection AddPersistenceServices(this IServiceCollection services)
    {
        // TODO: Configure DbContext and register Repositories here
        return services;
    }
}
