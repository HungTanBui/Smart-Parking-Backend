using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;

namespace SmartParking.Session.Persistence;

public static class PersistenceDependencyInjection
{
    public static IServiceCollection AddSessionPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SessionDb")
            ?? "Server=localhost;Database=SmartParking_Session;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<SessionDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IParkingSessionRepository, ParkingSessionRepository>();
        services.AddScoped<ICheckoutSyncTaskRepository, CheckoutSyncTaskRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
