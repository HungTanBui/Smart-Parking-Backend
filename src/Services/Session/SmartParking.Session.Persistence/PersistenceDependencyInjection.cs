using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;
using SmartParking.Session.Domain.Entities;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Session.Persistence;

public static class PersistenceDependencyInjection
{
    /// <summary>Registers the Session database context and repositories.</summary>
    /// <param name="services">Service collection.</param><param name="configuration">Application configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddSessionPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SessionDb")
            ?? "Server=localhost;Database=SmartParking_Session;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddStatusAudit(rules => rules
            .Track<ParkingSession>(AuditModules.Session, AuditActions.SessionStatusChange,
                s => s.Id.ToString(), s => s.ParkingLotId,
                s => new { s.SessionCode, plate = PiiMask.Plate(s.EntryLicensePlate), s.SlotCode, s.TotalFeeVnd, s.CheckoutPaymentStatus }));

        services.AddDbContext<SessionDbContext>((sp, options) =>
            options.UseSqlServer(connectionString).UseStatusAudit(sp));

        services.AddScoped<IParkingSessionRepository, ParkingSessionRepository>();
        services.AddScoped<ILostTicketDocumentRepository, LostTicketDocumentRepository>();
        services.AddScoped<ICheckoutSyncTaskRepository, CheckoutSyncTaskRepository>();
        services.AddScoped<ISlotViolationRepository, SlotViolationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
