using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Payment.Persistence.Repositories;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Payment.Persistence;

/// <summary>
/// Extension methods for registering Payment persistence layer dependencies.
/// </summary>
public static class PersistenceDependencyInjection
{
    /// <summary>
    /// Adds database context and repositories to the dependency injection container.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured service collection.</returns>
    public static IServiceCollection AddPaymentPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("PaymentDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=localhost;Database=SmartParking_Payment;Trusted_Connection=True;TrustServerCertificate=true;";

        services.AddStatusAudit(rules => rules
            .Track<PaymentTransaction>(AuditModules.Payment, AuditActions.PaymentStatusChange,
                t => t.Id.ToString(), t => t.LotId,
                // FailureReason can hold a raw exception message (hosts, gRPC status), and managers read these rows:
                // keep only the gateway response code and whether a reason exists; the full text stays on the transaction.
                t => new
                {
                    t.TransactionReference, t.OrderReferenceId, t.Amount, t.PaymentMethod, t.PaymentType,
                    responseCode = t.VnpayResponseCode, hasFailureReason = !string.IsNullOrWhiteSpace(t.FailureReason)
                })
            // Wallet rows carry no lot and must never copy the bank account fields.
            .Track<WalletTransaction>(AuditModules.Payment, AuditActions.WalletStatusChange,
                w => w.Id.ToString(), _ => null,
                w => new { w.TransactionType, w.Amount, w.ReferenceId }));

        services.AddDbContext<PaymentDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(PaymentDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorNumbersToAdd: null);
            });
            options.ConfigureWarnings(warnings =>
                warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
            options.UseStatusAudit(sp);
        });

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ILoyaltyRepository, LoyaltyRepository>();
        services.AddScoped<IReceiptRepository, ReceiptRepository>();
        services.AddScoped<IVatInvoiceRepository, VatInvoiceRepository>();
        services.AddScoped<IInvoiceAuditLogRepository, InvoiceAuditLogRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
