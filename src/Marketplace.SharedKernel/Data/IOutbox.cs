namespace Marketplace.SharedKernel.Data;

/// <summary>
/// Queues an event in the current unit of work, so it is committed atomically with the
/// change it announces. The outbox dispatcher delivers queued events afterwards to every <c>IOutboxHandler</c>.
/// Never put secrets or private addresses in the payload.
/// </summary>
public interface IOutbox
{
    void Enqueue(string type, object payload);
}
