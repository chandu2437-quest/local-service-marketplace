using Marketplace.Modules.Notifications.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Notifications.DataAccess;

public interface INotificationStore
{
    Task<bool> WasSentAsync(Guid eventId, string kind, Guid recipientUserId, CancellationToken cancellationToken);
    /// <summary>Records a sent message at once, so a later failure in the same event cannot make it go out again.</summary>
    Task RecordSentAsync(NotificationDelivery delivery, CancellationToken cancellationToken);
}

internal sealed class NotificationStore(IMarketplaceDb db) : INotificationStore
{
    public Task<bool> WasSentAsync(Guid eventId, string kind, Guid recipientUserId, CancellationToken cancellationToken) =>
        db.Set<NotificationDelivery>().AnyAsync(d => d.EventId == eventId && d.Kind == kind && d.RecipientUserId == recipientUserId, cancellationToken);

    public async Task RecordSentAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        db.Set<NotificationDelivery>().Add(delivery);
        await db.SaveChangesAsync(cancellationToken);
    }
}
