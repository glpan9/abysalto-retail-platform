using MassTransit;

namespace Cart.Api;

// Consumes CartCheckedOut idempotently: a redelivery of the same MessageId is
// recognised and skipped, so the downstream effect happens once even though
// delivery is at-least-once.
public sealed class CartCheckedOutConsumer : IConsumer<CartCheckedOut>
{
    private readonly IProcessedMessageStore _processed;
    private readonly ILogger<CartCheckedOutConsumer> _logger;

    public CartCheckedOutConsumer(IProcessedMessageStore processed, ILogger<CartCheckedOutConsumer> logger)
    {
        _processed = processed;
        _logger = logger;
    }

    public Task Consume(ConsumeContext<CartCheckedOut> context)
    {
        var messageId = context.Message.MessageId;

        // Claim the id atomically so concurrent redeliveries cannot both run the
        // effect. The effect here is a no-op log, so claiming first is safe. In
        // production the claim and the effect commit together (a durable inbox row
        // written in the consume transaction); a real effect would move into that
        // boundary so a failure rolls the claim back and the message is retried.
        if (!_processed.TryMarkProcessed(messageId))
        {
            _logger.LogInformation("CartCheckedOut {MessageId} already handled; skipping duplicate.", messageId);
            return Task.CompletedTask;
        }

        _logger.LogInformation("Handled CartCheckedOut {MessageId} for cart {CartId}.", messageId, context.Message.CartId);
        return Task.CompletedTask;
    }
}
