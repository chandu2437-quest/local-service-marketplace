namespace Marketplace.SharedKernel.Data;

/// <summary>One line of the audit log. <c>DataJson</c> never holds personal data or secrets.</summary>
public sealed record AuditRecord(
    long Id, DateTimeOffset OccurredAtUtc, Guid? ActorUserId, string ActorKind, string Action,
    string EntityType, string EntityId, string? Reason, string? DataJson);

/// <param name="Action">An exact action, or a prefix ending in a dot ("booking.").</param>
/// <param name="BeforeId">Only entries older than this one: the id of the last entry of the previous page.</param>
public sealed record AuditQuery(
    string? EntityType = null, string? EntityId = null, string? Action = null, Guid? ActorUserId = null, long? BeforeId = null, int Limit = 50);

/// <summary>Reads the audit log, newest first. The caller decides who may read it.</summary>
public interface IAuditReader
{
    Task<IReadOnlyList<AuditRecord>> ListAsync(AuditQuery query, CancellationToken cancellationToken);
}
