using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Infrastructure.Persistence;

internal sealed class AuditReader(MarketplaceDbContext db) : IAuditReader
{
    public async Task<IReadOnlyList<AuditRecord>> ListAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        var entries = db.Set<AuditEntry>().AsNoTracking();
        if (query.EntityType is { Length: > 0 } entityType) entries = entries.Where(e => e.EntityType == entityType);
        if (query.EntityId is { Length: > 0 } entityId) entries = entries.Where(e => e.EntityId == entityId);
        if (query.Action is { Length: > 0 } action)
            entries = action.EndsWith('.') ? entries.Where(e => e.Action.StartsWith(action)) : entries.Where(e => e.Action == action);
        if (query.ActorUserId is { } actor) entries = entries.Where(e => e.ActorUserId == actor);
        if (query.BeforeId is { } before) entries = entries.Where(e => e.Id < before);
        return await entries.OrderByDescending(e => e.Id).Take(query.Limit)
            .Select(e => new AuditRecord(e.Id, e.OccurredAtUtc, e.ActorUserId, e.ActorKind, e.Action, e.EntityType, e.EntityId, e.Reason, e.DataJson))
            .ToListAsync(cancellationToken);
    }
}

internal sealed class OutboxMonitor(MarketplaceDbContext db, TimeProvider clock) : IOutboxMonitor
{
    public async Task<IReadOnlyList<DeadLetter>> ListDeadLettersAsync(int limit, CancellationToken cancellationToken) =>
        await db.Set<OutboxMessage>().AsNoTracking().Where(m => m.DeadLetteredAtUtc != null && m.ProcessedAtUtc == null)
            .OrderByDescending(m => m.DeadLetteredAtUtc).Take(limit)
            .Select(m => new DeadLetter(m.Id, m.Type, m.OccurredAtUtc, m.DeadLetteredAtUtc!.Value, m.Attempts, m.LastError))
            .ToListAsync(cancellationToken);

    public async Task<bool> RetryAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var message = await db.Set<OutboxMessage>()
            .FirstOrDefaultAsync(m => m.Id == eventId && m.DeadLetteredAtUtc != null && m.ProcessedAtUtc == null, cancellationToken);
        if (message is null) return false;
        (message.DeadLetteredAtUtc, message.Attempts, message.NextAttemptAtUtc) = (null, 0, clock.GetUtcNow());
        // Saves the unit of work, so the caller's audit entry is committed with the change.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
