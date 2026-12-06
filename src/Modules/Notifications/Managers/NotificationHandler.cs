using Marketplace.Modules.Notifications.BusinessObjects;
using Marketplace.Modules.Notifications.Configuration;
using Marketplace.Modules.Notifications.DataAccess;
using Marketplace.Modules.Notifications.DataObjects;
using Marketplace.SharedKernel.Messaging;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Notifications.Managers;

/// <summary>
/// Turns outbox events into emails. Each person gets each message of an event once, however
/// often the event is delivered. A failure to send stops the event so the dispatcher retries
/// it; the messages already sent are remembered and not repeated.
/// </summary>
internal sealed class NotificationHandler(
    INotificationStore store, IUserDirectory users, IProviderDirectory providers, IEmailSender email,
    IOptions<NotificationsOptions> options, TimeProvider clock) : IOutboxHandler
{
    public bool Handles(string type) => NotificationTemplates.Covers(type);

    public async Task HandleAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var drafts = NotificationTemplates.For(outboxEvent, options.Value.SiteUrl);
        if (drafts.Count == 0) return;

        var owners = await providers.ListOwnersAsync(
            [.. drafts.Where(d => d.Audience.ProviderId is not null).Select(d => d.Audience.ProviderId!.Value).Distinct()], cancellationToken);
        var recipients = drafts.ToDictionary(d => d, d => d.Audience.UserId is { } userId
            ? [userId]
            : owners.GetValueOrDefault(d.Audience.ProviderId!.Value, []));
        var people = await users.GetAsync([.. recipients.Values.SelectMany(ids => ids).Distinct()], cancellationToken);

        foreach (var (draft, userIds) in recipients)
        {
            foreach (var userId in userIds.Distinct())
            {
                if (!people.TryGetValue(userId, out var person) || string.IsNullOrWhiteSpace(person.Email)) continue;
                if (await store.WasSentAsync(outboxEvent.Id, draft.Kind, userId, cancellationToken)) continue;
                await email.SendAsync(new EmailMessage(person.Email, draft.Subject, draft.Body), cancellationToken);
                await store.RecordSentAsync(new NotificationDelivery
                {
                    Id = Guid.CreateVersion7(), EventId = outboxEvent.Id, Kind = draft.Kind, RecipientUserId = userId, SentAtUtc = clock.GetUtcNow(),
                }, cancellationToken);
            }
        }
    }
}
