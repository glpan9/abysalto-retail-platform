using System.Collections.Concurrent;

namespace Cart.Api;

// Tracks which integration messages have already been handled, so a redelivery is a
// no-op. In-memory for the demo; a durable inbox table is the production form.
public interface IProcessedMessageStore
{
    // Records the message as processed. Returns true the first time, false if it was
    // already handled (a duplicate).
    bool TryMarkProcessed(Guid messageId);

    int ProcessedCount { get; }
}

public sealed class InMemoryProcessedMessageStore : IProcessedMessageStore
{
    private readonly ConcurrentDictionary<Guid, byte> _processed = new();

    public bool TryMarkProcessed(Guid messageId) => _processed.TryAdd(messageId, 0);

    public int ProcessedCount => _processed.Count;
}
