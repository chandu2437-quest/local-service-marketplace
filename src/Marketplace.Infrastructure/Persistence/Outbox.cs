using System.Text.Json;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.SharedKernel.Data;

namespace Marketplace.Infrastructure.Persistence;

internal sealed class Outbox(MarketplaceDbContext db, TimeProvider clock) : IOutbox
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Enqueue(string type, object payload) =>
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(), Type = type, PayloadJson = JsonSerializer.Serialize(payload, Json), OccurredAtUtc = clock.GetUtcNow(),
        });
}
