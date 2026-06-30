using Cart.Api;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CartService.Tests.Messaging;

// Group G5: the consumer dedups on MessageId, so a duplicate delivery is handled
// once. Uses MassTransit's in-memory test harness, no broker required.
public sealed class IdempotentConsumerTests
{
    [Fact]
    public async Task G5_duplicate_delivery_is_handled_once()
    {
        await using var provider = new ServiceCollection()
            .AddSingleton<IProcessedMessageStore, InMemoryProcessedMessageStore>()
            .AddMassTransitTestHarness(x => x.AddConsumer<CartCheckedOutConsumer>())
            .BuildServiceProvider(true);

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        try
        {
            var messageId = Guid.NewGuid();
            var checkedOut = new CartCheckedOut(
                messageId, Guid.NewGuid(), Guid.NewGuid(), "cust",
                new List<CheckedOutLine> { new("P1", 1, 100) });

            await harness.Bus.Publish(checkedOut);
            await harness.Bus.Publish(checkedOut);

            // Wait until the bus is idle, then both deliveries have been consumed.
            await harness.InactivityTask;

            Assert.Equal(2, harness.Consumed.Select<CartCheckedOut>().Count());

            // But the effect ran once: the duplicate was deduped on MessageId.
            var store = provider.GetRequiredService<IProcessedMessageStore>();
            Assert.Equal(1, store.ProcessedCount);
        }
        finally
        {
            await harness.Stop();
        }
    }
}
