using System.Text.Json;

namespace Marketplace.SharedKernel.Messaging;

/// <summary>An event taken from the outbox, after the change it announces was committed.</summary>
public sealed record OutboxEvent(Guid Id, string Type, JsonElement Payload, DateTimeOffset OccurredAtUtc)
{
    public Guid? Guid(string name) =>
        Payload.ValueKind == JsonValueKind.Object && Payload.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) ? id : null;

    public string? Text(string name) =>
        Payload.ValueKind == JsonValueKind.Object && Payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public long? Number(string name) =>
        Payload.ValueKind == JsonValueKind.Object && Payload.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    public DateTimeOffset? Time(string name) =>
        Payload.ValueKind == JsonValueKind.Object && Payload.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var time) ? time : null;

    public IReadOnlyList<Guid> Guids(string name) =>
        Payload.ValueKind == JsonValueKind.Object && Payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String && item.TryGetGuid(out _)).Select(item => item.GetGuid())]
            : [];
}

/// <summary>
/// Reacts to outbox events. The dispatcher calls every handler that wants an event, as the
/// system actor, in one unit of work that is saved together with the event being marked
/// handled. An event can be delivered more than once (a crash, a retry), so handlers must
/// give the same result when they see it again. Events written before a handler existed
/// may lack fields: ignore what cannot be read rather than fail.
/// </summary>
public interface IOutboxHandler
{
    bool Handles(string type);
    Task HandleAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken);
}

/// <summary>Delivers queued outbox events. The background service calls it on a timer; tests call it directly.</summary>
public interface IOutboxDispatcher
{
    /// <summary>Delivers the events that are due. Returns how many were handled successfully.</summary>
    Task<int> DispatchPendingAsync(CancellationToken cancellationToken);
}
