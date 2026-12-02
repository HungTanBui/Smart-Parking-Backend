using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Application.Common.Behaviors;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;

namespace SmartParking.Payment.Application;

/// <summary>
/// Extension methods for registering Payment Application services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds Payment Application dependencies including MediatR and FluentValidation.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The configured service collection.</returns>
    public static IServiceCollection AddPaymentApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddScoped<IPaymentCompletionService, PaymentCompletionService>();
        services.AddScoped<ILoyaltyAwardService, LoyaltyAwardService>();
        services.AddScoped<IWalletBookingReconciliationService, WalletBookingReconciliationService>();
        services.AddScoped<DebtReminderProcessor>();
        services.AddSingleton<IVatInvoiceResendLimiter>(_ => new InMemoryVatInvoiceResendLimiter());
        services.AddSingleton<ILotRevenueSnapshotCache>(_ => new InMemoryLotRevenueSnapshotCache());
        services.AddValidatorsFromAssembly(assembly);

        return services;
    }
}

