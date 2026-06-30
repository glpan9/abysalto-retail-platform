using MassTransit;

namespace Cart.Api;

public static class MessagingServiceCollectionExtensions
{
    // Wires MassTransit over RabbitMQ with the CartCheckedOut consumer and the outbox
    // relay. Called only when a broker is configured; the outbox is the source of
    // truth and the service works without it.
    public static IServiceCollection AddCartMessaging(this IServiceCollection services, string rabbitHost)
    {
        services.AddSingleton<IProcessedMessageStore, InMemoryProcessedMessageStore>();

        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<CartCheckedOutConsumer>();
            bus.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(rabbitHost);
                cfg.ConfigureEndpoints(context);
            });
        });

        services.AddHostedService<OutboxRelay>();

        return services;
    }
}
