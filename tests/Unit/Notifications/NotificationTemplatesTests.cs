using System.Text.Json;
using Marketplace.Modules.Notifications.BusinessObjects;
using Marketplace.SharedKernel.Messaging;

namespace Marketplace.UnitTests.Notifications;

public sealed class NotificationTemplatesTests
{
    private const string Site = "https://web.example/";
    private static readonly Guid Consumer = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Provider = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Other = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Thing = Guid.Parse("00000000-0000-0000-0000-000000000009");

    private static OutboxEvent Event(string type, object payload) =>
        new(Guid.NewGuid(), type, JsonSerializer.SerializeToElement(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)), DateTimeOffset.UtcNow);

    [Fact]
    public void Every_invited_business_is_told_about_a_request_with_a_link_to_answer_it()
    {
        var drafts = NotificationTemplates.For(Event("request.matched", new
        {
            requestId = Thing, reference = "RQ-1234ABCD", categoryName = "Fence repair", city = "Irving", region = "TX", providerIds = new[] { Provider, Other },
        }), Site);

        Assert.Equal([Audience.OwnersOf(Provider), Audience.OwnersOf(Other)], drafts.Select(d => d.Audience));
        Assert.All(drafts, d => Assert.Equal("New request near you: Fence repair in Irving", d.Subject));
        Assert.Contains($"https://web.example/business/{Provider}/opportunities/{Thing}", drafts[0].Body);
        Assert.Contains($"/business/{Other}/opportunities/", drafts[1].Body);
    }

    [Fact]
    public void The_consumer_is_told_about_an_offer_with_its_price()
    {
        var draft = Assert.Single(NotificationTemplates.For(Event("offer.submitted", new
        {
            requestId = Thing, consumerUserId = Consumer, reference = "RQ-1234ABCD", categoryName = "Fence repair", providerName = "Fence Folk", amount = 1234550, currency = "USD",
        }), Site));

        Assert.Equal(Audience.User(Consumer), draft.Audience);
        Assert.Contains("Fence Folk sent you an offer of 12,345.50 USD", draft.Body);
        Assert.EndsWith($"https://web.example/requests/{Thing}", draft.Body);
    }

    [Fact]
    public void A_booking_is_announced_to_both_sides_in_the_providers_local_time_without_any_address()
    {
        var payload = new
        {
            bookingId = Thing, quoteId = Guid.NewGuid(), providerId = Provider, consumerUserId = Consumer, reference = "BK-1234ABCD",
            serviceName = "Tidy up", providerName = "Sparkle & Co", startUtc = new DateTimeOffset(2026, 12, 12, 16, 0, 0, TimeSpan.Zero), timeZoneId = "America/Chicago",
        };

        var confirmed = NotificationTemplates.For(Event("booking.confirmed", payload), Site);
        Assert.Equal(["booking.confirmed.consumer", "booking.confirmed.provider"], confirmed.Select(d => d.Kind));
        Assert.Equal((Audience.User(Consumer), Audience.OwnersOf(Provider)), (confirmed[0].Audience, confirmed[1].Audience));
        Assert.Equal("Booking confirmed: Tidy up with Sparkle & Co", confirmed[0].Subject);
        Assert.All(confirmed, d => Assert.Contains("Saturday, December 12, 2026 at 10:00 AM (America/Chicago)", d.Subject + d.Body));
        Assert.Contains($"https://web.example/bookings/{Thing}", confirmed[0].Body);
        Assert.Contains($"https://web.example/business/{Provider}/calendar", confirmed[1].Body);

        var cancelled = NotificationTemplates.For(Event("booking.cancelled", payload), Site);
        Assert.StartsWith("Booking cancelled:", cancelled[0].Subject);
        Assert.Contains("That time is free again.", cancelled[1].Body);
    }

    [Theory]
    [InlineData("booked", "The customer booked another offer.")]
    [InlineData("withdrawn", "The customer withdrew the request.")]
    public void Providers_whose_offers_close_are_told_why(string reason, string expected)
    {
        var drafts = NotificationTemplates.For(Event("offer.closed", new { requestId = Thing, reference = "RQ-1", categoryName = "Fence repair", reason, providerIds = new[] { Provider } }), Site);
        Assert.StartsWith(expected, Assert.Single(drafts).Body);
    }

    [Fact]
    public void Without_a_site_address_messages_carry_no_links_and_incomplete_or_unknown_events_produce_nothing()
    {
        var accepted = Assert.Single(NotificationTemplates.For(
            Event("offer.accepted", new { requestId = Thing, offerId = Guid.NewGuid(), providerId = Provider, reference = "RQ-1", categoryName = "Fence repair" }), siteUrl: null));
        Assert.DoesNotContain("http", accepted.Body);
        Assert.Contains("nothing is booked", accepted.Body);

        // An event written before notifications existed (no names, no reference).
        Assert.Empty(NotificationTemplates.For(Event("booking.confirmed", new { bookingId = Thing, providerId = Provider, consumerUserId = Consumer, startUtc = DateTimeOffset.UtcNow }), Site));
        Assert.Empty(NotificationTemplates.For(Event("booking.completed", new { bookingId = Thing }), Site));
        Assert.False(NotificationTemplates.Covers("booking.started"));
        Assert.True(NotificationTemplates.Covers("offer.closed"));
    }

    [Fact]
    public void The_person_who_reported_a_problem_is_told_what_happens_without_what_was_written()
    {
        object Payload(object? extra = null) => new
        {
            caseId = Thing, reference = "CS-1234ABCD", bookingId = Other, bookingReference = "BK-9999AAAA", openedByUserId = Consumer, kind = "Quality", extra,
        };

        var opened = Assert.Single(NotificationTemplates.For(Event("case.opened", Payload(new { responseHours = 24 })), Site));
        Assert.Equal((Audience.User(Consumer), "We received your report (CS-1234ABCD)"), (opened.Audience, opened.Subject));
        Assert.Contains("about booking BK-9999AAAA", opened.Body);
        Assert.Contains("within 24 hours", opened.Body);
        Assert.Contains($"https://web.example/support/cases/{Thing}", opened.Body);

        Assert.Equal("Support replied to your report (CS-1234ABCD)", Assert.Single(NotificationTemplates.For(Event("case.replied", Payload()), Site)).Subject);
        Assert.Equal("Your report CS-1234ABCD is resolved", Assert.Single(NotificationTemplates.For(Event("case.resolved", Payload()), Site)).Subject);

        // A case staff opened themselves has nobody to tell.
        Assert.Empty(NotificationTemplates.For(Event("case.replied", new { caseId = Thing, reference = "CS-1234ABCD", openedByUserId = (Guid?)null }), Site));
    }

    [Fact]
    public void The_consumer_is_told_about_a_refund_staff_issued()
    {
        var draft = Assert.Single(NotificationTemplates.For(Event("payment.refunded", new
        {
            bookingId = Thing, consumerUserId = Consumer, providerId = Provider, amount = 2500, currency = "USD", reference = "BK-9999AAAA",
            serviceName = "Tidy up", providerName = "Sparkle",
        }), Site));

        Assert.Equal((Audience.User(Consumer), "Refund of 25.00 USD for booking BK-9999AAAA"), (draft.Audience, draft.Subject));
        Assert.Contains("(Tidy up with Sparkle)", draft.Body);
        Assert.Contains($"https://web.example/bookings/{Thing}", draft.Body);
        Assert.Empty(NotificationTemplates.For(Event("payment.refunded", new { bookingId = Thing, consumerUserId = Consumer, amount = 2500, currency = "USD" }), Site));
    }

    [Fact]
    public void The_consumer_is_invited_to_review_a_completed_job()
    {
        var draft = Assert.Single(NotificationTemplates.For(Event("booking.completed", new
        {
            bookingId = Thing, consumerUserId = Consumer, providerId = Provider, reference = "BK-9999AAAA", serviceName = "Tidy up", providerName = "Sparkle",
        }), Site));

        Assert.Equal((Audience.User(Consumer), "How was Tidy up with Sparkle?"), (draft.Audience, draft.Subject));
        Assert.Contains($"https://web.example/bookings/{Thing}", draft.Body);
        // Events written before this email existed carry too little to send it.
        Assert.Empty(NotificationTemplates.For(Event("booking.completed", new { bookingId = Thing, providerId = Provider }), Site));
    }
}
