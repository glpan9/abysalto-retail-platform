using System.Text.Json;
using Cart.Infrastructure;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Cart.Api;

// Forwards unpublished outbox rows to the broker, then marks them processed. If a
// publish succeeds but the mark does not persist, the row is retried next cycle and
// the consumer dedups it: that is the at-least-once half of the delivery guarantee.
public sealed class OutboxRelay : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxRelay> _logger;

    public OutboxRelay(IServiceScopeFactory scopeFactory, ILogger<OutboxRelay> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox relay cycle failed; will retry.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task PublishPendingAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CartDbContext>();
        var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();

        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(50)
            .ToListAsync(stoppingToken);

        foreach (var message in pending)
        {
            var checkedOut = JsonSerializer.Deserialize<CartCheckedOut>(message.Payload, JsonOptions);
            if (checkedOut is not null)
            {
                await publishEndpoint.Publish(checkedOut, stoppingToken);
            }

            message.MarkProcessed();
        }

        if (pending.Count > 0)
        {
            await db.SaveChangesAsync(stoppingToken);
        }
    }
}
