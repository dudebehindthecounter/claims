using Claims.Api.Infrastructure.Persistence;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// A consumer of claim events. Handlers mutate <paramref name="db"/> but never save: the dispatcher saves the side effect
/// and the idempotency marker together.
/// </summary>
public interface IEventHandler
{
    /// <summary>Stable consumer name, used in the idempotency key (EventId, Name).</summary>
    string Name { get; }
    bool CanHandle(string eventType);
    Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct);
}
