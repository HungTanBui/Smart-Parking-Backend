using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Payment.Persistence.Repositories;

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

        services.AddDbContext<PaymentDbContext>(options =>
        {
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(PaymentDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorNumbersToAdd: null);
            });
            options.ConfigureWarnings(warnings =>
                warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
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
