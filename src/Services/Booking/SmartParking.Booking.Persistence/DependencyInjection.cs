using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Persistence.Concurrency;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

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

        services.AddStatusAudit(rules => rules
            .Track<Reservation>(AuditModules.Booking, AuditActions.ReservationStatusChange,
                r => r.Id.ToString(), r => r.ParkingLotId,
                r => new { r.ReservationCode, plate = PiiMask.Plate(r.PlateNumber), r.SlotCode, r.TotalAmount, r.CancellationRefundPercent })
            .Track<MonthlySubscription>(AuditModules.Booking, AuditActions.SubscriptionStatusChange,
                m => m.Id.ToString(), m => m.ParkingLotId,
                m => new { m.SubscriptionCode, plate = PiiMask.Plate(m.PlateNumber), m.PlanType, m.TotalAmount, m.EndDate, m.CancellationRefundPercent })
            // An order only knows its subscription id; the lot lives on the subscription, so these rows stay admin-only
            // unless the subscription is loaded alongside.
            .Track<SubscriptionOrder>(AuditModules.Booking, AuditActions.SubscriptionOrderStatusChange,
                o => o.Id.ToString(), o => o.MonthlySubscription?.ParkingLotId,
                o => new { o.OrderCode, o.OrderType, o.Months, o.Amount, o.MonthlySubscriptionId }));

        services.AddDbContext<BookingDbContext>((sp, options) =>
            options.UseSqlServer(connectionString).UseStatusAudit(sp));

        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IReservationExtensionRepository, ReservationExtensionRepository>();
        services.AddScoped<IMonthlySubscriptionRepository, MonthlySubscriptionRepository>();
        services.AddScoped<ISubscriptionQuotaLock, SqlSubscriptionQuotaLock>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
