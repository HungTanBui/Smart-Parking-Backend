using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Notification.Domain.Interfaces;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Persistence;

/// <summary>
/// Registers the Notification persistence layer.
/// </summary>
public static class PersistenceDependencyInjection
{
    /// <summary>
    /// Adds the DbContext, repository and unit of work.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration (ConnectionStrings:NotificationDb).</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddNotificationPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("NotificationDb")
            ?? "Server=localhost;Database=SmartParking_Notification;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<NotificationDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(NotificationDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null);
            }));

        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
