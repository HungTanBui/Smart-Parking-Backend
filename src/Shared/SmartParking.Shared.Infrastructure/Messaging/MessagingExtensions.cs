using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartParking.Shared.Infrastructure.Messaging;

/// <summary>
/// One MassTransit setup for every service, so transport, retry and endpoint naming stay the same everywhere.
/// </summary>
public static class MessagingExtensions
{
    /// <summary>
    /// Registers MassTransit on RabbitMQ or the in-memory transport (from <see cref="MessageBrokerSettings"/>)
    /// with incremental retry and kebab-case endpoints. The license is read by MassTransit from MT_LICENSE / MT_LICENSE_PATH.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="configure">Registers the service's consumers, sagas and outbox.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddSmartParkingBus(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configure = null)
    {
        var settings = configuration.GetSection(MessageBrokerSettings.SectionName).Get<MessageBrokerSettings>()
            ?? new MessageBrokerSettings();

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();
            configure?.Invoke(x);

            if (string.Equals(settings.Provider, "RabbitMQ", StringComparison.OrdinalIgnoreCase))
            {
                x.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(settings.Host, settings.Port, settings.VirtualHost, h =>
                    {
                        h.Username(settings.Username);
                        h.Password(settings.Password);
                    });
                    ConfigureCommon(cfg, context, settings);
                });
            }
            else
            {
                x.UsingInMemory((context, cfg) => ConfigureCommon(cfg, context, settings));
            }
        });

        return services;
    }

    /// <summary>
    /// Applies the retry policy and creates receive endpoints for every registered consumer and saga.
    /// </summary>
    /// <typeparam name="TEndpoint">The transport's receive endpoint configurator.</typeparam>
    /// <param name="cfg">The bus factory configurator.</param>
    /// <param name="context">The bus registration context.</param>
    /// <param name="settings">The broker settings.</param>
    private static void ConfigureCommon<TEndpoint>(IBusFactoryConfigurator<TEndpoint> cfg, IBusRegistrationContext context, MessageBrokerSettings settings)
        where TEndpoint : IReceiveEndpointConfigurator
    {
        cfg.UseMessageRetry(r => r.Incremental(
            settings.RetryLimit,
            TimeSpan.FromSeconds(settings.InitialIntervalSeconds),
            TimeSpan.FromSeconds(settings.IntervalIncrementSeconds)));
        cfg.ConfigureEndpoints(context);
    }
}
