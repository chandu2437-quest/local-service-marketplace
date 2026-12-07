using System.Reflection;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.Messaging;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Operations.Managers;

/// <summary>An audit entry with the name of who acted.</summary>
public sealed record AuditLine(AuditRecord Entry, string? ActorName);

public sealed record FeatureFlag(string Name, bool Enabled);

/// <summary>What platform staff see of the platform itself: the audit log, events that could not be delivered, feature flags.</summary>
public interface IPlatformManager
{
    /// <summary>The audit log, newest first. Admin and support.</summary>
    Task<IReadOnlyList<AuditLine>> ListAuditAsync(AuditQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<DeadLetter>> ListDeadLettersAsync(CancellationToken cancellationToken);
    /// <summary>Puts a set-aside event back in the queue. Admin only.</summary>
    Task RetryDeadLetterAsync(Guid eventId, CancellationToken cancellationToken);
    IReadOnlyList<FeatureFlag> ListFeatureFlags();
}

internal sealed class PlatformManager(
    IAuditReader auditReader, IOutboxMonitor outboxMonitor, IUserDirectory users, ICurrentActor actor, IAuditLog audit,
    IOptions<FeatureFlagsOptions> flags) : IPlatformManager
{
    private const int MaxPageSize = 200;

    public async Task<IReadOnlyList<AuditLine>> ListAuditAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        RequireStaff();
        var errors = new ValidationErrors().Optional("entityType", query.EntityType, 100).Optional("entityId", query.EntityId, 100).Optional("action", query.Action, 100);
        if (!string.IsNullOrWhiteSpace(query.EntityId) && string.IsNullOrWhiteSpace(query.EntityType)) errors.Add("entityType", "Say what kind of record the id belongs to.");
        errors.ThrowIfAny();

        var entries = await auditReader.ListAsync(query with
        {
            EntityType = query.EntityType?.Trim(), EntityId = query.EntityId?.Trim(), Action = query.Action?.Trim(), Limit = Math.Clamp(query.Limit, 1, MaxPageSize),
        }, cancellationToken);
        var people = await users.GetAsync([.. entries.Where(e => e.ActorUserId is not null).Select(e => e.ActorUserId!.Value).Distinct()], cancellationToken);
        return [.. entries.Select(e => new AuditLine(e, e.ActorUserId is { } id ? people.GetValueOrDefault(id)?.DisplayName : null))];
    }

    public async Task<IReadOnlyList<DeadLetter>> ListDeadLettersAsync(CancellationToken cancellationToken)
    {
        RequireStaff();
        return await outboxMonitor.ListDeadLettersAsync(MaxPageSize, cancellationToken);
    }

    public async Task RetryDeadLetterAsync(Guid eventId, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (actor.PlatformRole != PlatformRole.Admin) throw Errors.Forbidden();
        audit.Record("outbox.retried", "OutboxEvent", eventId.ToString());
        if (!await outboxMonitor.RetryAsync(eventId, cancellationToken)) throw Errors.NotFound("That event is not waiting to be retried.");
    }

    public IReadOnlyList<FeatureFlag> ListFeatureFlags()
    {
        RequireStaff();
        return [.. typeof(FeatureFlagsOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(bool)).OrderBy(p => p.Name)
            .Select(p => new FeatureFlag(p.Name, (bool)p.GetValue(flags.Value)!))];
    }

    private void RequireStaff()
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
    }
}
