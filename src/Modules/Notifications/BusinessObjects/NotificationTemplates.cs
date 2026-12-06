using System.Globalization;
using Marketplace.SharedKernel.Messaging;

namespace Marketplace.Modules.Notifications.BusinessObjects;

/// <summary>Who a notification is for: one user, or the owners of a provider.</summary>
public sealed record Audience(Guid? UserId, Guid? ProviderId)
{
    public static Audience User(Guid userId) => new(userId, null);
    public static Audience OwnersOf(Guid providerId) => new(null, providerId);
}

/// <param name="Kind">Names the message within its event, so each person gets each message once.</param>
public sealed record NotificationDraft(string Kind, Audience Audience, string Subject, string Body);

/// <summary>
/// The words of every notification, built from an outbox event. Pure text: no lookups.
/// Messages say what happened and where to look; they never carry an address, a person's
/// contact details or a code. An event that lacks what a message needs produces nothing.
/// </summary>
public static class NotificationTemplates
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    public static bool Covers(string type) => type is
        "request.matched" or "offer.submitted" or "offer.accepted" or "offer.closed" or "booking.confirmed" or "booking.cancelled";

    public static IReadOnlyList<NotificationDraft> For(OutboxEvent e, string? siteUrl)
    {
        var site = string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.TrimEnd('/');
        string Link(string intro, string path) => site is null ? "" : $"\n\n{intro}\n{site}{path}";

        var reference = e.Text("reference");
        var category = e.Text("categoryName");
        switch (e.Type)
        {
            case "request.matched" when e.Guid("requestId") is { } requestId && category is not null && reference is not null:
                var where = e.Text("city") is { } city ? $" in {city}" : "";
                return [.. e.Guids("providerIds").Select(providerId => new NotificationDraft("request.matched", Audience.OwnersOf(providerId),
                    $"New request near you: {category}{where}",
                    $"A customer{where} is asking for {category} and you are one of a few businesses invited to offer a price."
                    + $"\n\nReference: {reference}"
                    + Link("See what they need and send an offer:", $"/business/{providerId}/opportunities/{requestId}")))];

            case "offer.submitted" when e.Guid("requestId") is { } requestId && e.Guid("consumerUserId") is { } consumer && reference is not null:
                var from = e.Text("providerName") ?? "A provider";
                var price = e.Number("amount") is { } amount && e.Text("currency") is { } currency ? $" of {Money(amount, currency)}" : "";
                return [new NotificationDraft("offer.submitted", Audience.User(consumer),
                    $"You have an offer for your {category ?? "request"}",
                    $"{from} sent you an offer{price} for your request {reference}."
                    + Link("Compare your offers and accept one:", $"/requests/{requestId}"))];

            case "offer.accepted" when e.Guid("providerId") is { } providerId && e.Guid("requestId") is { } requestId && reference is not null:
                return [new NotificationDraft("offer.accepted", Audience.OwnersOf(providerId),
                    $"Your offer was accepted ({reference})",
                    $"The customer accepted your offer for {category ?? "their request"} ({reference})."
                    + " They still have to choose a time and pay. We will tell you when the booking is confirmed; until then nothing is booked."
                    + Link("Your offer:", $"/business/{providerId}/opportunities/{requestId}"))];

            case "offer.closed" when reference is not null:
                var why = e.Text("reason") == "booked" ? "The customer booked another offer." : "The customer withdrew the request.";
                return [.. e.Guids("providerIds").Select(providerId => new NotificationDraft("offer.closed", Audience.OwnersOf(providerId),
                    $"Request {reference} is closed",
                    $"{why} Your offer for {category ?? "the request"} ({reference}) is closed and there is nothing more to do."))];

            case "booking.confirmed" or "booking.cancelled"
                when e.Guid("bookingId") is { } bookingId && e.Guid("consumerUserId") is { } consumer && e.Guid("providerId") is { } providerId
                     && reference is not null && e.Text("serviceName") is { } service && e.Text("providerName") is { } provider
                     && e.Time("startUtc") is { } start:
                var when = When(start, e.Text("timeZoneId"));
                var confirmed = e.Type == "booking.confirmed";
                return
                [
                    new NotificationDraft($"{e.Type}.consumer", Audience.User(consumer),
                        confirmed ? $"Booking confirmed: {service} with {provider}" : $"Booking cancelled: {service} with {provider}",
                        (confirmed
                            ? $"Your payment was received and your booking {reference} is confirmed.\n\n{service} with {provider}\n{when}"
                            : $"Your booking {reference} was cancelled.\n\n{service} with {provider}\n{when}\n\nIf a refund is due it is shown on the booking.")
                        + Link("Your booking:", $"/bookings/{bookingId}")),
                    new NotificationDraft($"{e.Type}.provider", Audience.OwnersOf(providerId),
                        confirmed ? $"New booking: {service}, {when}" : $"Booking cancelled: {service}, {when}",
                        (confirmed
                            ? $"A customer booked and paid for {service}.\n\n{when}\nReference: {reference}\n\nThe address is on your calendar page."
                            : $"The booking {reference} for {service} was cancelled.\n\n{when}\n\nThat time is free again.")
                        + Link("Your calendar:", $"/business/{providerId}/calendar")),
                ];

            default:
                return [];
        }
    }

    public static string Money(long minorUnits, string currency) => $"{(minorUnits / 100m).ToString("N2", English)} {currency}";

    /// <summary>The time in the provider's own time zone, which is where the job happens.</summary>
    public static string When(DateTimeOffset startUtc, string? timeZoneId)
    {
        var zone = timeZoneId is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var found) ? found : TimeZoneInfo.Utc;
        var local = TimeZoneInfo.ConvertTime(startUtc, zone);
        return $"{local.ToString("dddd, MMMM d, yyyy 'at' h:mm tt", English)} ({zone.Id})";
    }
}
