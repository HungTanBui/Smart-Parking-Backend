using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Persistence.Concurrency;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;

namespace SmartParking.Booking.Persistence;

/// <summary>
/// Registers Persistence layer dependencies and database context for the Booking microservice.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers EF Core DbContext, Repositories, and UnitOfWork for Booking service.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddBookingPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("BookingDb")
            ?? "Server=localhost;Database=SmartParking_Booking;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddDbContext<BookingDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IMonthlySubscriptionRepository, MonthlySubscriptionRepository>();
        services.AddScoped<ISubscriptionQuotaLock, SqlSubscriptionQuotaLock>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
