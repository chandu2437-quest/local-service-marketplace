using System.Net;
using System.Text.Json;
using Marketplace.IntegrationTests.Support;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 6 acceptance, second part: verified reviews, deals that every price shows, and
/// figures that agree with the bookings and the ledger they summarise.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ReviewsDealsReportsTests(MarketplaceApi api)
{
    private const long Total = BookingScenario.Total;
    private const string Organizations = BookingScenario.Organizations;
    private readonly BookingScenario _scenario = new(api);

    private static async Task CompleteAsync(BookingScenario.Provider provider, Guid bookingId)
    {
        (await provider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/start", null)).EnsureSuccessStatusCode();
        (await provider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/complete", null)).EnsureSuccessStatusCode();
    }

    private static async Task<string> SlugAsync(BookingScenario.Provider provider) =>
        (await provider.Owner.GetJsonAsync($"{Organizations}/{provider.Id}")).GetProperty("slug").GetString()!;

    private static Task<HttpResponseMessage> QuoteAsync(HttpClient client, BookingScenario.Provider provider) =>
        client.PostJsonAsync("/v1/quotes", new
        {
            serviceId = provider.ServiceId, location = BookingScenario.Irving,
            inputs = new { bedrooms = 2, bathrooms = 2, cleaningType = "standard", frequency = "once" },
        });

    // ---- Reviews -----------------------------------------------------------------------------
    [Fact]
    public async Task Only_the_customer_of_a_completed_booking_can_review_it_once_and_an_admin_can_hide_it()
    {
        var provider = await _scenario.NewProviderAsync();
        var slug = await SlugAsync(provider);
        var booked = await _scenario.ConfirmedBookingAsync(provider);
        var review = new { bookingId = booked.BookingId, rating = 5, text = "Spotless. Would book again." };

        // Not before the job is done.
        var early = await booked.Consumer.GetJsonAsync($"/v1/reviews/bookings/{booked.BookingId}");
        Assert.Equal((false, "You can review this job once it is completed."), (early.GetProperty("canReview").GetBoolean(), early.GetProperty("whyNot").GetString()));
        await (await booked.Consumer.PostJsonAsync("/v1/reviews", review)).ShouldBeProblemAsync(409, "review.not_reviewable");

        await CompleteAsync(provider, booked.BookingId);
        Assert.True((await booked.Consumer.GetJsonAsync($"/v1/reviews/bookings/{booked.BookingId}")).GetProperty("canReview").GetBoolean());

        // Nobody but the customer: not a stranger, not the provider.
        await (await api.NewUser(out _).PostJsonAsync("/v1/reviews", review)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await provider.Owner.PostJsonAsync("/v1/reviews", review)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await provider.Owner.GetAsync($"/v1/reviews/bookings/{booked.BookingId}")).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().PostJsonAsync("/v1/reviews", review)).StatusCode);
        await (await booked.Consumer.PostJsonAsync("/v1/reviews", new { bookingId = booked.BookingId, rating = 6 })).ShouldBeProblemAsync(422, "request.invalid");

        // Five attempts at once leave exactly one review.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => booked.Consumer.PostJsonAsync("/v1/reviews", review)));
        Assert.Single(attempts, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, attempts.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await (await booked.Consumer.PostJsonAsync("/v1/reviews", review)).ShouldBeProblemAsync(409, "review.already_reviewed");
        var mine = await booked.Consumer.GetJsonAsync($"/v1/reviews/bookings/{booked.BookingId}");
        Assert.Equal((false, "Published", 5), (mine.GetProperty("canReview").GetBoolean(), mine.GetProperty("status").GetString(), mine.GetProperty("review").GetProperty("rating").GetInt32()));

        // Anyone can read it on the storefront: first name and initial only.
        var shown = await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/reviews");
        Assert.Equal((5.0m, 1), (shown.GetProperty("average").GetDecimal(), shown.GetProperty("count").GetInt32()));
        var only = shown.GetProperty("reviews")[0];
        Assert.Equal(("Test U.", "Spotless. Would book again.", "Tidy up"),
            (only.GetProperty("authorName").GetString(), only.GetProperty("text").GetString(), only.GetProperty("serviceName").GetString()));

        // A second customer is less happy; the average follows.
        var second = await _scenario.ConfirmedBookingAsync(provider, slot: 8);
        await CompleteAsync(provider, second.BookingId);
        var poor = await (await second.Consumer.PostJsonAsync("/v1/reviews", new { bookingId = second.BookingId, rating = 2 })).ReadJsonAsync();
        var both = await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/reviews");
        Assert.Equal((3.5m, 2), (both.GetProperty("average").GetDecimal(), both.GetProperty("count").GetInt32()));

        // An admin takes one down with a reason; it no longer counts, but it is kept and can come back.
        var poorId = poor.GetProperty("id").GetGuid();
        var admin = await api.SignInAsync("admin");
        var support = await api.SignInAsync("support");
        await (await support.PostJsonAsync($"/v1/admin/reviews/{poorId}/hide", new { reason = "Abusive." })).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await admin.PostJsonAsync($"/v1/admin/reviews/{poorId}/hide", new { reason = "" })).ShouldBeProblemAsync(422, "request.invalid");
        var hidden = await (await admin.PostJsonAsync($"/v1/admin/reviews/{poorId}/hide", new { reason = "Written about another business." })).ReadJsonAsync();
        Assert.Equal(("Hidden", "Written about another business.", second.Reference),
            (hidden.GetProperty("status").GetString(), hidden.GetProperty("hiddenReason").GetString(), hidden.GetProperty("bookingReference").GetString()));
        var after = await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/reviews");
        Assert.Equal((5.0m, 1), (after.GetProperty("average").GetDecimal(), after.GetProperty("count").GetInt32()));
        Assert.Equal("Hidden", (await second.Consumer.GetJsonAsync($"/v1/reviews/bookings/{second.BookingId}")).GetProperty("status").GetString());
        Assert.Contains((await support.GetJsonAsync("/v1/admin/reviews?status=Hidden")).EnumerateArray(), r => r.GetProperty("id").GetGuid() == poorId);
        await (await second.Consumer.GetAsync("/v1/admin/reviews")).ShouldBeProblemAsync(403, "auth.forbidden");
        (await admin.PostJsonAsync($"/v1/admin/reviews/{poorId}/restore", new { reason = "Checked: it is about this business." })).EnsureSuccessStatusCode();
        Assert.Equal(2, (await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/reviews")).GetProperty("count").GetInt32());
        var trail = await admin.GetJsonAsync($"/v1/admin/audit?entityType=Review&entityId={poorId}");
        Assert.Equal(["review.restored", "review.hidden", "review.published"], trail.EnumerateArray().Select(e => e.GetProperty("action").GetString()!).ToArray());

        // Each customer was invited to review when the job was completed.
        await api.DispatchOutboxAsync();
        Assert.Contains(await api.EmailSubjectsAsync(booked.ConsumerEmail), subject => subject.StartsWith("How was Tidy up with Ops Test"));

        // A cancelled booking is never reviewable.
        var cancelled = await _scenario.ConfirmedBookingAsync(provider, slot: 16);
        (await cancelled.Consumer.PostJsonAsync($"/v1/bookings/{cancelled.BookingId}/cancel", new { reason = "Plans changed" })).EnsureSuccessStatusCode();
        await (await cancelled.Consumer.PostJsonAsync("/v1/reviews", new { bookingId = cancelled.BookingId, rating = 1 })).ShouldBeProblemAsync(409, "review.not_reviewable");
    }

    // ---- Deals -------------------------------------------------------------------------------
    [Fact]
    public async Task A_deal_lowers_every_price_of_its_service_while_it_runs_and_saved_prices_never_change()
    {
        var provider = await _scenario.NewProviderAsync();
        var slug = await SlugAsync(provider);
        var deals = $"{Organizations}/{provider.Id}/deals";
        var customer = api.NewUser(out _);
        var ends = DateTimeOffset.UtcNow.AddDays(14);
        object Deal(int percentOff = 20, DateTimeOffset? endsAtUtc = null, DateTimeOffset? startsAtUtc = null, Guid? serviceId = null) =>
            new { serviceId = serviceId ?? provider.ServiceId, title = "Winter special", percentOff, startsAtUtc, endsAtUtc = endsAtUtc ?? ends };

        var before = await (await QuoteAsync(customer, provider)).ReadJsonAsync();
        Assert.Equal(Total, before.GetProperty("total").GetInt64());

        // Only the owner makes deals, within limits.
        await (await api.NewUser(out _).PostJsonAsync(deals, Deal())).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await provider.Owner.PostJsonAsync(deals, Deal(percentOff: 80))).ShouldBeProblemAsync(422, "request.invalid");
        await (await provider.Owner.PostJsonAsync(deals, Deal(endsAtUtc: DateTimeOffset.UtcNow.AddDays(-1)))).ShouldBeProblemAsync(422, "request.invalid");
        await (await provider.Owner.PostJsonAsync(deals, Deal(endsAtUtc: DateTimeOffset.UtcNow.AddDays(200)))).ShouldBeProblemAsync(422, "request.invalid");
        await (await provider.Owner.PostJsonAsync(deals, Deal(serviceId: Guid.NewGuid()))).ShouldBeProblemAsync(422, "request.invalid");

        var created = await provider.Owner.PostJsonAsync(deals, Deal());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var deal = await created.ReadJsonAsync();
        var dealId = deal.GetProperty("id").GetGuid();
        Assert.Equal(("Live", "Tidy up"), (deal.GetProperty("state").GetString(), deal.GetProperty("serviceName").GetString()));
        await (await provider.Owner.PostJsonAsync(deals, Deal(percentOff: 30))).ShouldBeProblemAsync(409, "deal.service_has_deal");

        // The same scope now costs 20% less, with a line that says why: in a saved price and in search results.
        var during = await (await QuoteAsync(customer, provider)).ReadJsonAsync();
        Assert.Equal(8000, during.GetProperty("total").GetInt64());
        var line = during.GetProperty("lines").EnumerateArray().Last();
        Assert.Equal(("deal", "Deal: Winter special (20% off)", -2000L),
            (line.GetProperty("code").GetString(), line.GetProperty("label").GetString(), line.GetProperty("amount").GetInt64()));
        var scope = Uri.EscapeDataString("""{"bedrooms":2,"bathrooms":2,"cleaningType":"standard","frequency":"once"}""");
        var search = await api.Anonymous().GetJsonAsync($"/v1/services/search?category=residential-cleaning&location={BookingScenario.Irving}&scope={scope}&limit=50");
        var mine = search.GetProperty("priced").EnumerateArray().Where(o => o.GetProperty("serviceId").GetGuid() == provider.ServiceId).ToList();
        Assert.All(mine, offer => Assert.Equal(8000, offer.GetProperty("price").GetProperty("total").GetInt64()));

        // It is listed on the storefront and among the deals near the customer, with its lowest price.
        var onStorefront = Assert.Single((await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/deals")).EnumerateArray());
        Assert.Equal((dealId, 20, 5200L), (onStorefront.GetProperty("id").GetGuid(), onStorefront.GetProperty("percentOff").GetInt32(), onStorefront.GetProperty("fromAmount").GetInt64())); // lowest scope 65.00, less 20%
        var nearby = await api.Anonymous().GetJsonAsync($"/v1/deals?location={BookingScenario.Irving}");
        var listed = Assert.Single(nearby.GetProperty("deals").EnumerateArray(), d => d.GetProperty("id").GetGuid() == dealId);
        Assert.Equal(slug, listed.GetProperty("providerSlug").GetString());
        await (await api.Anonymous().GetAsync("/v1/deals?location=nowhere-at-all")).ShouldBeProblemAsync(422, "request.invalid");

        // What is booked is the discounted total.
        var booked = await _scenario.PendingBookingAsync(provider);
        Assert.Equal(8000, (await booked.Consumer.GetJsonAsync($"/v1/bookings/{booked.BookingId}")).GetProperty("total").GetInt64());

        // The owner ends the deal: new prices are back to normal, the saved price keeps what it promised.
        await (await api.NewUser(out _).PostAsync($"/v1/provider/deals/{dealId}/end", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        var ended = await (await provider.Owner.PostAsync($"/v1/provider/deals/{dealId}/end", null)).ReadJsonAsync();
        Assert.Equal("Ended", ended.GetProperty("state").GetString());
        Assert.Equal(Total, (await (await QuoteAsync(customer, provider)).ReadJsonAsync()).GetProperty("total").GetInt64());
        Assert.Equal(8000, (await customer.GetJsonAsync($"/v1/quotes/{during.GetProperty("id").GetGuid()}")).GetProperty("total").GetInt64());
        Assert.Empty((await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/deals")).EnumerateArray());

        // A deal that starts later changes nothing yet, and counts as the service's one deal.
        var later = await (await provider.Owner.PostJsonAsync(deals, Deal(percentOff: 50, startsAtUtc: DateTimeOffset.UtcNow.AddDays(3)))).ReadJsonAsync();
        Assert.Equal("Scheduled", later.GetProperty("state").GetString());
        Assert.Equal(Total, (await (await QuoteAsync(customer, provider)).ReadJsonAsync()).GetProperty("total").GetInt64());
        Assert.Equal(["Scheduled", "Ended"], (await provider.Owner.GetJsonAsync(deals)).EnumerateArray().Select(d => d.GetProperty("state").GetString()!).ToArray());
    }

    // ---- Reports -----------------------------------------------------------------------------
    [Fact]
    public async Task Figures_for_a_provider_and_for_the_marketplace_follow_from_bookings_and_the_ledger()
    {
        var provider = await _scenario.NewProviderAsync();
        var admin = await api.SignInAsync("admin");

        // Three paid bookings: one completed, one completed and partly refunded, one cancelled.
        var first = await _scenario.ConfirmedBookingAsync(provider);
        var second = await _scenario.ConfirmedBookingAsync(provider, slot: 8);
        var third = await _scenario.ConfirmedBookingAsync(provider, slot: 16);
        await CompleteAsync(provider, first.BookingId);
        await CompleteAsync(provider, second.BookingId);
        (await admin.PostJsonAsync($"/v1/admin/bookings/{second.BookingId}/refunds", new { amount = 2500, reason = "Part of the job." })).EnsureSuccessStatusCode();
        (await third.Consumer.PostJsonAsync($"/v1/bookings/{third.BookingId}/cancel", new { reason = "Plans changed" })).EnsureSuccessStatusCode();

        // The provider keeps what was paid and not refunded, less the 8% commission frozen on each booking.
        var summary = await provider.Owner.GetJsonAsync($"{Organizations}/{provider.Id}/summary");
        Assert.Equal(2, summary.GetProperty("completedThisMonth").GetInt32());
        Assert.Equal(800 + 600, summary.GetProperty("commissionThisMonth").GetInt64());
        Assert.Equal((Total - 800) + (Total - 2500 - 600), summary.GetProperty("earnedThisMonth").GetInt64());
        Assert.Equal((3, 3, 2, 1), (summary.GetProperty("pricesSaved").GetInt32(), summary.GetProperty("booked").GetInt32(),
            summary.GetProperty("completed").GetInt32(), summary.GetProperty("cancelled").GetInt32()));
        Assert.Equal((0, "America/Chicago", "USD"), (summary.GetProperty("jobsToday").GetInt32(), summary.GetProperty("timeZoneId").GetString(), summary.GetProperty("currency").GetString()));
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("nextJobUtc").ValueKind);
        await (await api.NewUser(out _).GetAsync($"{Organizations}/{provider.Id}/summary")).ShouldBeProblemAsync(403, "auth.forbidden");
        (await (await api.SignInAsync("support")).GetAsync($"{Organizations}/{provider.Id}/summary")).EnsureSuccessStatusCode();

        // The marketplace's month includes at least these (other tests add their own).
        var report = await (await api.SignInAsync("support")).GetJsonAsync("/v1/admin/reports/revenue");
        Assert.Equal(6, report.GetProperty("months").GetArrayLength());
        var month = report.GetProperty("months")[0];
        Assert.Equal(DateTimeOffset.UtcNow.ToString("yyyy-MM-01"), month.GetProperty("month").GetString());
        Assert.True(month.GetProperty("charged").GetInt64() >= 3 * Total);
        Assert.True(month.GetProperty("refunded").GetInt64() >= 2500 + Total);
        Assert.True(month.GetProperty("completedJobs").GetInt32() >= 2);
        Assert.True(month.GetProperty("commission").GetInt64() >= 1400);
        Assert.True(month.GetProperty("cancelledBookings").GetInt32() >= 1);
        Assert.True(report.GetProperty("completedJobsEver").GetInt32() >= 2);
        Assert.Equal(2, (await admin.GetJsonAsync("/v1/admin/reports/revenue?months=2")).GetProperty("months").GetArrayLength());
        await (await first.Consumer.GetAsync("/v1/admin/reports/revenue")).ShouldBeProblemAsync(403, "auth.forbidden");
    }
}
