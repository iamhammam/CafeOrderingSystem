namespace CafeOrdering.Infrastructure.Persistence;

/// <summary>Primary idempotency guard for payment webhooks: the event id is the primary key.</summary>
public sealed class ProcessedGatewayEvent
{
    private ProcessedGatewayEvent() { }

    public ProcessedGatewayEvent(string eventId, string reference, string outcome, DateTimeOffset processedAt)
    {
        EventId = eventId;
        Reference = reference;
        Outcome = outcome;
        ProcessedAt = processedAt;
    }

    public string EventId { get; private set; } = string.Empty;
    public string Reference { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; private set; }
}
