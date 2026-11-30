using System.Text.Json;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;

namespace Marketplace.Infrastructure.Persistence;

internal sealed class AuditLog(MarketplaceDbContext db, ICurrentActor actor, TimeProvider clock) : IAuditLog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Record(string action, string entityType, string entityId, string? reason = null, object? data = null) =>
        db.Set<AuditEntry>().Add(new AuditEntry
        {
            OccurredAtUtc = clock.GetUtcNow(),
            ActorUserId = actor.UserId,
            ActorKind = actor switch
            {
                { IsSystem: true } => "system",
                { PlatformRole: PlatformRole.Admin } => "admin",
                { PlatformRole: PlatformRole.Support } => "support",
                _ => "user",
            },
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Reason = reason,
            DataJson = data is null ? null : JsonSerializer.Serialize(data, Json),
        });
}
