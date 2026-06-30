namespace Cart.Infrastructure;

// A message staged for publication. Written in the same transaction as the state
// change it describes, so the change and the intent to publish commit together;
// a relay later forwards it to the broker and marks it processed.
public sealed class OutboxMessage
{
    public Guid MessageId { get; private set; }
    public Guid CorrelationId { get; private set; }
    public string Type { get; private set; }
    public string Payload { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    // EF materialisation only.
    private OutboxMessage()
    {
        Type = string.Empty;
        Payload = string.Empty;
    }

    public OutboxMessage(Guid messageId, Guid correlationId, string type, string payload)
    {
        MessageId = messageId;
        CorrelationId = correlationId;
        Type = type;
        Payload = payload;
        OccurredAt = DateTimeOffset.UtcNow;
    }

    public void MarkProcessed() => ProcessedAt = DateTimeOffset.UtcNow;
}
