using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Marketplace.IntegrationTests.Support;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.Modules.Pricing.DataObjects;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 4 acceptance: slots, holds, bookings and sandbox payments. Two people can never
/// reserve one slot, and a retried or replayed request never books or charges twice.
/// Every test works with its own provider, so calendars do not interfere.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BookingTests(MarketplaceApi api)
{
    private const string Organizations = "/v1/provider/organizations";
    private const string Irving = "75038";
    private const string WebhookSecret = "local-development-only-webhook-secret-000000"; // appsettings.Development.json
    private static readonly object Scope = new { bedrooms = 2, bathrooms = 2, cleaningType = "standard", frequency = "once" };
    private const long Total = 5000 + 2000 + 3000;
    private static readonly object Address = new { line1 = "12 Example Street", line2 = "Apt 4", city = "Irving", region = "TX", postalCode = Irving };

    private sealed record Provider(HttpClient Owner, Guid Id, Guid ServiceId);

    private static object Hours(int startMinute = 0, int endMinute = 24 * 60) => new
    {
        travelBufferMinutes = 30,
        windows = Enum.GetNames<DayOfWeek>().Select(day => new { day, startMinute, endMinute }).ToArray(),
    };

    /// <summary>An approved business with one cleaning service (90 minutes), open around the clock, with payouts set up.</summary>
    private async Task<Provider> NewProviderAsync(bool hours = true, bool payouts = true)
    {
        var owner = api.NewUser(out _);
        var provider = await (await owner.PostJsonAsync(Organizations,
            new { typeKey = "organization", displayName = $"Booking Test {Guid.NewGuid():N}"[..26], timeZoneId = "America/Chicago" })).ReadJsonAsync();
        var id = provider.GetProperty("id").GetGuid();
        (await owner.PutJsonAsync($"{Organizations}/{id}", new
        {
            displayName = provider.GetProperty("displayName").GetString(), about = "A fictional cleaner for booking tests.",
            timeZoneId = "America/Chicago", rowVersion = provider.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/service-area", new { postalCode = Irving, serviceRadiusKm = 10 })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/verification", new { legalName = "Booking Test LLC (fictional)" })).EnsureSuccessStatusCode();
        var categoryId = (await api.Anonymous().GetJsonAsync("/v1/categories/residential-cleaning")).GetProperty("category").GetProperty("id").GetGuid();
        var service = await (await owner.PostJsonAsync($"{Organizations}/{id}/services", new
        {
            categoryId, name = "Tidy up", description = "A fictional service.", durationMinutes = 90,
            priceRules = new
            {
                currency = "USD", baseAmount = 5000,
                adjustments = new object[] { new { field = "bedrooms", kind = "perUnit", amount = 1000 }, new { field = "bathrooms", kind = "perUnit", amount = 1500 } },
            },
        })).ReadJsonAsync();
        var serviceId = service.GetProperty("summary").GetProperty("id").GetGuid();
        (await owner.PostAsync($"/v1/provider/services/{serviceId}/publish", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"{Organizations}/{id}/submit", null)).EnsureSuccessStatusCode();
        (await (await api.SignInAsync("admin")).PostJsonAsync($"/v1/admin/providers/{id}/review",
            new { decision = "Approve", reason = "Checked for a test." })).EnsureSuccessStatusCode();
        if (hours) (await owner.PutJsonAsync($"{Organizations}/{id}/calendar", Hours())).EnsureSuccessStatusCode();
        if (payouts) (await owner.PostAsync($"{Organizations}/{id}/payouts/onboarding", null)).EnsureSuccessStatusCode();
        return new Provider(owner, id, serviceId);
    }

    private static async Task<Guid> QuoteAsync(HttpClient consumer, Provider provider) =>
        (await (await consumer.PostJsonAsync("/v1/quotes", new { serviceId = provider.ServiceId, location = Irving, inputs = Scope })).ReadJsonAsync())
        .GetProperty("id").GetGuid();

    /// <summary>Start times offered for the provider's service; <paramref name="dayOffset"/> picks a later local day.</summary>
    private async Task<List<DateTimeOffset>> SlotsAsync(Provider provider, int dayOffset = 0, HttpClient? client = null)
    {
        var availability = await (client ?? api.Anonymous()).GetJsonAsync($"/v1/services/{provider.ServiceId}/slots?days=14");
        Assert.True(availability.GetProperty("bookable").GetBoolean());
        return [.. availability.GetProperty("days").EnumerateArray().Skip(dayOffset)
            .SelectMany(d => d.GetProperty("slots").EnumerateArray()).Select(s => s.GetProperty("startUtc").GetDateTimeOffset())];
    }

    private static Task<HttpResponseMessage> HoldAsync(HttpClient consumer, Guid quoteId, DateTimeOffset startUtc) =>
        consumer.PostJsonAsync("/v1/holds", new { quoteId, startUtc });

    private static async Task<HttpResponseMessage> BookAsync(HttpClient consumer, Guid holdId, string? key, object? address = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/bookings")
        {
            Content = JsonContent.Create(new { holdId, address = address ?? Address, accessInstructions = "Gate code 0000 (fictional)" }, options: MarketplaceApi.Json),
        };
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return await consumer.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PayAsync(HttpClient consumer, Guid bookingId, string outcome = "succeeded") =>
        consumer.PostJsonAsync($"/v1/payments/sandbox/bookings/{bookingId}/simulate", new { outcome });

    /// <summary>A consumer with a booking awaiting payment at the given (or first offered) time.</summary>
    private async Task<(HttpClient Consumer, Guid BookingId, DateTimeOffset StartUtc)> PendingBookingAsync(Provider provider, DateTimeOffset? startUtc = null)
    {
        var consumer = api.NewUser(out _);
        var start = startUtc ?? (await SlotsAsync(provider, dayOffset: 3))[0];
        var hold = await (await HoldAsync(consumer, await QuoteAsync(consumer, provider), start)).ReadJsonAsync();
        var booking = await (await BookAsync(consumer, hold.GetProperty("id").GetGuid(), Guid.NewGuid().ToString())).ReadJsonAsync();
        return (consumer, booking.GetProperty("id").GetGuid(), start);
    }

    private async Task<(HttpClient Consumer, Guid BookingId, DateTimeOffset StartUtc)> ConfirmedBookingAsync(Provider provider, DateTimeOffset? startUtc = null)
    {
        var pending = await PendingBookingAsync(provider, startUtc);
        (await PayAsync(pending.Consumer, pending.BookingId)).EnsureSuccessStatusCode();
        return pending;
    }

    private Task<T> DbAsync<T>(Func<Infrastructure.Persistence.MarketplaceDbContext, Task<T>> work) => api.AsActorAsync(actor => actor.BecomeSystem(), work);

    private static string Status(JsonElement booking) => booking.GetProperty("status").GetString()!;

    private static string? PaymentStatus(JsonElement booking) => booking.GetProperty("paymentStatus").GetString();

    // ---- The acceptance journey ------------------------------------------------------------

    [Fact]
    public async Task Consumer_holds_a_slot_books_pays_and_the_provider_carries_out_the_job()
    {
        var provider = await NewProviderAsync();
        var consumer = api.NewUser(out _);
        var quoteId = await QuoteAsync(consumer, provider);
        var slots = await SlotsAsync(provider, dayOffset: 2);
        var start = slots[4];

        // Hold: ten minutes to pay.
        var held = await HoldAsync(consumer, quoteId, start);
        Assert.Equal(HttpStatusCode.Created, held.StatusCode);
        var hold = await held.ReadJsonAsync();
        Assert.Equal(start.AddMinutes(90), hold.GetProperty("endUtc").GetDateTimeOffset());
        var holdFor = hold.GetProperty("expiresAtUtc").GetDateTimeOffset() - DateTimeOffset.UtcNow;
        Assert.InRange(holdFor, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));

        // Booking: awaiting payment, with the quoted total.
        var created = await BookAsync(consumer, hold.GetProperty("id").GetGuid(), "journey-" + Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = await created.ReadJsonAsync();
        var bookingId = booking.GetProperty("id").GetGuid();
        Assert.Equal(("PaymentPending", "Pending"), (Status(booking), PaymentStatus(booking)));
        Assert.Equal(Total, booking.GetProperty("total").GetInt64());
        Assert.StartsWith("BK-", booking.GetProperty("reference").GetString());
        Assert.Equal("12 Example Street", booking.GetProperty("address").GetProperty("line1").GetString());

        // The provider sees the job but not the address until it is paid for.
        var beforePayment = await provider.Owner.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(JsonValueKind.Null, beforePayment.GetProperty("address").ValueKind);
        Assert.Equal(JsonValueKind.Null, beforePayment.GetProperty("accessInstructions").ValueKind);

        // Payment is confirmed by the processor's signed event, not by the browser.
        Assert.Equal("Applied", (await (await PayAsync(consumer, bookingId)).ReadJsonAsync()).GetProperty("result").GetString());
        var confirmed = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Confirmed", "Paid"), (Status(confirmed), PaymentStatus(confirmed)));
        Assert.Equal(JsonValueKind.Null, confirmed.GetProperty("paymentDueAtUtc").ValueKind);

        var forProvider = await provider.Owner.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal("12 Example Street", forProvider.GetProperty("address").GetProperty("line1").GetString());
        Assert.Equal("Gate code 0000 (fictional)", forProvider.GetProperty("accessInstructions").GetString());

        // The time, and the travel gap around it, is no longer offered.
        var remaining = await SlotsAsync(provider, dayOffset: 2);
        Assert.DoesNotContain(start, remaining);
        Assert.DoesNotContain(remaining, s => s > start.AddMinutes(-120) && s < start.AddMinutes(120));
        Assert.Contains(start.AddMinutes(120), remaining);

        // Both sides find it in their lists.
        Assert.Contains((await consumer.GetJsonAsync("/v1/bookings")).EnumerateArray(), b => b.GetProperty("id").GetGuid() == bookingId);
        Assert.Contains((await provider.Owner.GetJsonAsync($"{Organizations}/{provider.Id}/bookings")).EnumerateArray(), b => b.GetProperty("id").GetGuid() == bookingId);

        // Only the provider moves the job along, in order.
        await (await consumer.PostAsync($"/v1/provider/bookings/{bookingId}/start", null)).ShouldBeProblemAsync(409, "booking.invalid_transition");
        await (await provider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/complete", null)).ShouldBeProblemAsync(409, "booking.invalid_transition");
        Assert.Equal("InProgress", Status(await (await provider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/start", null)).ReadJsonAsync()));
        Assert.Equal("Completed", Status(await (await provider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/complete", null)).ReadJsonAsync()));
        await (await consumer.PostJsonAsync($"/v1/bookings/{bookingId}/cancel", new { })).ShouldBeProblemAsync(409, "booking.invalid_transition");
    }

    // ---- Two people cannot reserve one slot ------------------------------------------------

    [Fact]
    public async Task Concurrent_holds_for_the_same_slot_give_it_to_exactly_one_person()
    {
        var provider = await NewProviderAsync();
        var start = (await SlotsAsync(provider, dayOffset: 2))[0];
        var consumers = Enumerable.Range(0, 10).Select(i => api.NewUser(out string _)).ToList();
        var quotes = await Task.WhenAll(consumers.Select(c => QuoteAsync(c, provider)));

        // Half ask for the same start, half for one overlapping it by an hour.
        var responses = await Task.WhenAll(consumers.Select((consumer, i) =>
            HoldAsync(consumer, quotes[i], i % 2 == 0 ? start : start.AddMinutes(30))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var losers = responses.Where(r => r.StatusCode != HttpStatusCode.Created).ToList();
        Assert.Equal(9, losers.Count);
        foreach (var loser in losers) await loser.ShouldBeProblemAsync(409, "booking.slot_unavailable");

        Assert.Equal(1, await DbAsync(db => db.Set<Hold>().CountAsync(h => h.ProviderId == provider.Id)));
    }

    [Fact]
    public async Task A_held_slot_cannot_be_taken_until_the_hold_expires()
    {
        var provider = await NewProviderAsync();
        var start = (await SlotsAsync(provider, dayOffset: 2))[0];
        var (first, second) = (api.NewUser(out _), api.NewUser(out _));
        var hold = await (await HoldAsync(first, await QuoteAsync(first, provider), start)).ReadJsonAsync();
        var holdId = hold.GetProperty("id").GetGuid();
        var secondQuote = await QuoteAsync(second, provider);

        await (await HoldAsync(second, secondQuote, start)).ShouldBeProblemAsync(409, "booking.slot_unavailable");
        // Inside the travel gap is just as unavailable.
        await (await HoldAsync(second, secondQuote, start.AddMinutes(90))).ShouldBeProblemAsync(409, "booking.slot_unavailable");
        Assert.DoesNotContain(start, await SlotsAsync(provider, dayOffset: 2));

        // Ten minutes pass without payment.
        await DbAsync(db => db.Set<Hold>().Where(h => h.Id == holdId).ExecuteUpdateAsync(u => u.SetProperty(h => h.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1))));
        Assert.Contains(start, await SlotsAsync(provider, dayOffset: 2));
        Assert.Equal(HttpStatusCode.Created, (await HoldAsync(second, secondQuote, start)).StatusCode);
        await (await BookAsync(first, holdId, Guid.NewGuid().ToString())).ShouldBeProblemAsync(409, "booking.hold_expired");
    }

    [Fact]
    public async Task Choosing_another_time_gives_the_first_one_back_and_a_hold_can_be_released()
    {
        var provider = await NewProviderAsync();
        var slots = await SlotsAsync(provider, dayOffset: 2);
        var consumer = api.NewUser(out _);
        var quoteId = await QuoteAsync(consumer, provider);

        (await HoldAsync(consumer, quoteId, slots[0])).EnsureSuccessStatusCode();
        var moved = await (await HoldAsync(consumer, quoteId, slots[10])).ReadJsonAsync();
        var offered = await SlotsAsync(provider, dayOffset: 2);
        Assert.Contains(slots[0], offered);
        Assert.DoesNotContain(slots[10], offered);

        Assert.Equal(HttpStatusCode.NoContent, (await consumer.DeleteAsync($"/v1/holds/{moved.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Contains(slots[10], await SlotsAsync(provider, dayOffset: 2));
        Assert.Equal(HttpStatusCode.NotFound, (await api.NewUser(out _).DeleteAsync($"/v1/holds/{moved.GetProperty("id").GetGuid()}")).StatusCode);
    }

    // ---- No duplicate booking or charge ----------------------------------------------------

    [Fact]
    public async Task A_retried_booking_request_returns_the_same_booking_and_one_payment()
    {
        var provider = await NewProviderAsync();
        var consumer = api.NewUser(out _);
        var hold = await (await HoldAsync(consumer, await QuoteAsync(consumer, provider), (await SlotsAsync(provider, dayOffset: 2))[0])).ReadJsonAsync();
        var holdId = hold.GetProperty("id").GetGuid();
        var key = "retry-" + Guid.NewGuid();

        await (await BookAsync(consumer, holdId, key: null)).ShouldBeProblemAsync(422, "request.invalid");

        // The same request sent five times at once, then once more later.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => BookAsync(consumer, holdId, key)));
        var later = await BookAsync(consumer, holdId, key);
        var ids = new HashSet<Guid>();
        foreach (var attempt in attempts.Append(later))
        {
            Assert.Equal(HttpStatusCode.Created, attempt.StatusCode);
            ids.Add((await attempt.ReadJsonAsync()).GetProperty("id").GetGuid());
        }
        var bookingId = Assert.Single(ids);
        Assert.Equal(1, await DbAsync(db => db.Set<Booking>().CountAsync(b => b.HoldId == holdId)));
        Assert.Equal(1, await DbAsync(db => db.Set<Payment>().CountAsync(p => p.BookingId == bookingId)));

        // A different key cannot reuse the hold either.
        await (await BookAsync(consumer, holdId, "other-" + Guid.NewGuid())).ShouldBeProblemAsync(409, "booking.hold_expired");
    }

    private static string Sign(string payload) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookSecret), Encoding.UTF8.GetBytes(payload)));

    private Task<HttpResponseMessage> WebhookAsync(string payload, string? signature)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/payments") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        if (signature is not null) request.Headers.Add("X-Payment-Signature", signature);
        return api.Anonymous().SendAsync(request);
    }

    private static string Event(string intentId, string type) =>
        JsonSerializer.Serialize(new { id = $"evt_test_{Guid.NewGuid():N}", type, intentId });

    [Fact]
    public async Task Webhooks_are_verified_and_each_event_is_applied_once()
    {
        var provider = await NewProviderAsync();
        var (consumer, bookingId, _) = await PendingBookingAsync(provider);
        var intentId = await DbAsync(db => db.Set<Payment>().Where(p => p.BookingId == bookingId).Select(p => p.ProcessorIntentId).SingleAsync());
        var paid = Event(intentId, "payment_intent.succeeded");

        // Unsigned, wrongly signed or altered after signing: refused, nothing changes.
        await (await WebhookAsync(paid, null)).ShouldBeProblemAsync(400, "payment.invalid_signature");
        await (await WebhookAsync(paid, Sign(paid + " "))).ShouldBeProblemAsync(400, "payment.invalid_signature");
        await (await WebhookAsync(paid.Replace("succeeded", "payment_failed"), Sign(paid))).ShouldBeProblemAsync(400, "payment.invalid_signature");
        Assert.Equal("PaymentPending", Status(await consumer.GetJsonAsync($"/v1/bookings/{bookingId}")));

        // Delivered three times at once and once more later: applied once.
        var deliveries = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => WebhookAsync(paid, Sign(paid))));
        var results = new List<string>();
        foreach (var delivery in deliveries.Append(await WebhookAsync(paid, Sign(paid))))
            results.Add((await delivery.ReadJsonAsync()).GetProperty("result").GetString()!);
        Assert.Single(results, r => r == "Applied");
        Assert.Equal(3, results.Count(r => r == "Duplicate"));

        // A late "failed" for the same payment, and an event about an unknown one, change nothing.
        var lateFailure = Event(intentId, "payment_intent.payment_failed");
        Assert.Equal("Ignored", (await (await WebhookAsync(lateFailure, Sign(lateFailure))).ReadJsonAsync()).GetProperty("result").GetString());
        var unknown = Event("pi_unknown", "payment_intent.succeeded");
        Assert.Equal("Ignored", (await (await WebhookAsync(unknown, Sign(unknown))).ReadJsonAsync()).GetProperty("result").GetString());

        var booking = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Confirmed", "Paid"), (Status(booking), PaymentStatus(booking)));
        var ledger = await DbAsync(db => db.Set<LedgerEntry>().Where(e => e.BookingId == bookingId).ToListAsync());
        Assert.Equal(Total, Assert.Single(ledger).Amount);
    }

    [Fact]
    public async Task A_declined_payment_can_be_retried_until_the_deadline()
    {
        var provider = await NewProviderAsync();
        var (consumer, bookingId, _) = await PendingBookingAsync(provider);

        (await PayAsync(consumer, bookingId, "failed")).EnsureSuccessStatusCode();
        var declined = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("PaymentPending", "Failed"), (Status(declined), PaymentStatus(declined)));

        (await PayAsync(consumer, bookingId)).EnsureSuccessStatusCode();
        var paid = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Confirmed", "Paid"), (Status(paid), PaymentStatus(paid)));

        await (await PayAsync(consumer, bookingId, "maybe")).ShouldBeProblemAsync(422, "request.invalid");
        await (await PayAsync(api.NewUser(out _), bookingId)).ShouldBeProblemAsync(404, "resource.not_found");
    }

    // ---- Paying too late -------------------------------------------------------------------

    private Task ExpirePaymentDeadlineAsync(Guid bookingId) =>
        DbAsync(db => db.Set<Booking>().Where(b => b.Id == bookingId).ExecuteUpdateAsync(u => u.SetProperty(b => b.PaymentDueAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1))));

    [Fact]
    public async Task An_unpaid_booking_loses_its_slot_and_a_late_payment_is_refunded_when_someone_else_has_it()
    {
        var provider = await NewProviderAsync();
        var (late, lateBookingId, start) = await PendingBookingAsync(provider);
        await ExpirePaymentDeadlineAsync(lateBookingId);

        Assert.Equal("Expired", Status(await late.GetJsonAsync($"/v1/bookings/{lateBookingId}")));
        Assert.Contains(start, await SlotsAsync(provider, dayOffset: 3));

        // Someone else books and pays for that time.
        var (_, winnerBookingId, _) = await ConfirmedBookingAsync(provider, start);

        // The first person's payment arrives after all: no double booking, the money goes back.
        Assert.Equal("Applied", (await (await PayAsync(late, lateBookingId)).ReadJsonAsync()).GetProperty("result").GetString());
        var refunded = await late.GetJsonAsync($"/v1/bookings/{lateBookingId}");
        Assert.Equal(("Expired", "Refunded"), (Status(refunded), PaymentStatus(refunded)));
        Assert.Equal(Total, refunded.GetProperty("refundedAmount").GetInt64());
        var ledger = await DbAsync(db => db.Set<LedgerEntry>().Where(e => e.BookingId == lateBookingId).OrderBy(e => e.Amount).Select(e => e.Amount).ToListAsync());
        Assert.Equal([-Total, Total], ledger);
        Assert.Equal("Confirmed", Status(await provider.Owner.GetJsonAsync($"/v1/bookings/{winnerBookingId}")));
    }

    [Fact]
    public async Task A_late_payment_still_confirms_the_booking_when_the_time_is_free()
    {
        var provider = await NewProviderAsync();
        var (consumer, bookingId, start) = await PendingBookingAsync(provider);
        await ExpirePaymentDeadlineAsync(bookingId);

        (await PayAsync(consumer, bookingId)).EnsureSuccessStatusCode();
        var booking = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Confirmed", "Paid"), (Status(booking), PaymentStatus(booking)));
        Assert.DoesNotContain(start, await SlotsAsync(provider, dayOffset: 3));
    }

    // ---- Cancelling ------------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_early_refunds_in_full_and_frees_the_time()
    {
        var provider = await NewProviderAsync();
        var (consumer, bookingId, start) = await ConfirmedBookingAsync(provider);
        var before = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.True(before.GetProperty("canCancel").GetBoolean());
        Assert.True(before.GetProperty("cancelRefunds").GetBoolean());

        var cancelled = await (await consumer.PostJsonAsync($"/v1/bookings/{bookingId}/cancel", new { reason = "Plans changed" })).ReadJsonAsync();
        Assert.Equal(("Cancelled", "Refunded"), (Status(cancelled), PaymentStatus(cancelled)));
        Assert.Equal(Total, cancelled.GetProperty("refundedAmount").GetInt64());
        Assert.False(cancelled.GetProperty("canCancel").GetBoolean());
        Assert.Contains(start, await SlotsAsync(provider, dayOffset: 3));
        Assert.Equal(0, await DbAsync(db => db.Set<LedgerEntry>().Where(e => e.BookingId == bookingId).SumAsync(e => e.Amount)));
        await (await consumer.PostJsonAsync($"/v1/bookings/{bookingId}/cancel", new { })).ShouldBeProblemAsync(409, "booking.invalid_transition");
    }

    [Fact]
    public async Task Cancelling_late_is_not_refunded_but_a_provider_cancellation_always_is()
    {
        var provider = await NewProviderAsync();
        var soon = (await SlotsAsync(provider))[0]; // about two hours from now
        Assert.True(soon - DateTimeOffset.UtcNow < TimeSpan.FromHours(24));

        var (consumer, lateCancel, _) = await ConfirmedBookingAsync(provider, soon);
        Assert.False((await consumer.GetJsonAsync($"/v1/bookings/{lateCancel}")).GetProperty("cancelRefunds").GetBoolean());
        var kept = await (await consumer.PostJsonAsync($"/v1/bookings/{lateCancel}/cancel", new { })).ReadJsonAsync();
        Assert.Equal(("Cancelled", "Paid"), (Status(kept), PaymentStatus(kept)));
        Assert.Equal(0, kept.GetProperty("refundedAmount").GetInt64());

        var (other, byProvider, _) = await ConfirmedBookingAsync(provider, soon);
        var missing = await (await provider.Owner.PostJsonAsync($"/v1/bookings/{byProvider}/cancel", new { })).ShouldBeProblemAsync(422, "request.invalid");
        Assert.True(missing.GetProperty("errors").TryGetProperty("reason", out _));
        (await provider.Owner.PostJsonAsync($"/v1/bookings/{byProvider}/cancel", new { reason = "Van broke down" })).EnsureSuccessStatusCode();
        var refunded = await other.GetJsonAsync($"/v1/bookings/{byProvider}");
        Assert.Equal(("Cancelled", "Refunded", "Van broke down"),
            (Status(refunded), PaymentStatus(refunded), refunded.GetProperty("cancellationReason").GetString()));
    }

    // ---- Who may see and do what -----------------------------------------------------------

    [Fact]
    public async Task Bookings_are_visible_only_to_the_consumer_the_provider_and_staff()
    {
        var provider = await NewProviderAsync();
        var (consumer, bookingId, _) = await ConfirmedBookingAsync(provider);
        var url = $"/v1/bookings/{bookingId}";
        var otherProvider = await NewProviderAsync(hours: false, payouts: false);

        Assert.Equal(HttpStatusCode.OK, (await consumer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await provider.Owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await api.SignInAsync("support")).GetAsync(url)).StatusCode);
        await (await api.NewUser(out _).GetAsync(url)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await otherProvider.Owner.GetAsync(url)).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().PostJsonAsync("/v1/holds", new { quoteId = Guid.NewGuid(), startUtc = DateTimeOffset.UtcNow })).StatusCode);

        await (await otherProvider.Owner.GetAsync($"{Organizations}/{provider.Id}/bookings")).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await otherProvider.Owner.PostAsync($"/v1/provider/bookings/{bookingId}/start", null)).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.Empty((await api.NewUser(out _).GetJsonAsync("/v1/bookings")).EnumerateArray());

        // Support reads; only an administrator may cancel on someone's behalf, with a reason.
        await (await (await api.SignInAsync("support")).PostJsonAsync($"{url}/cancel", new { reason = "Asked by phone" })).ShouldBeProblemAsync(403, "auth.forbidden");
        var byAdmin = await (await (await api.SignInAsync("admin")).PostJsonAsync($"{url}/cancel", new { reason = "Asked by phone" })).ReadJsonAsync();
        Assert.Equal(("Cancelled", "Refunded"), (Status(byAdmin), PaymentStatus(byAdmin)));
    }

    [Fact]
    public async Task The_service_address_is_stored_encrypted()
    {
        var provider = await NewProviderAsync();
        var (_, bookingId, _) = await PendingBookingAsync(provider);
        var stored = await DbAsync(db => db.Set<Booking>().Where(b => b.Id == bookingId).Select(b => new { b.PrivateDetails, b.PostalCode }).SingleAsync());
        Assert.DoesNotContain("Example Street", Encoding.UTF8.GetString(stored.PrivateDetails));
        Assert.DoesNotContain("Gate code", Encoding.UTF8.GetString(stored.PrivateDetails));
        Assert.Equal(Irving, stored.PostalCode);
    }

    // ---- Stripe ---------------------------------------------------------------------------

    private static Task<HttpResponseMessage> StripeWebhookAsync(HttpClient client, (string Payload, string Signature) webhook, string header = "Stripe-Signature")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/payments") { Content = new StringContent(webhook.Payload, Encoding.UTF8, "application/json") };
        request.Headers.Add(header, webhook.Signature);
        return client.SendAsync(request);
    }

    [Fact]
    public async Task With_stripe_a_provider_onboards_and_a_customer_pays_on_the_hosted_page_and_is_refunded_on_cancelling()
    {
        var stripe = new FakeStripe();
        await using var host = api.WithStripe(stripe);
        var provider = await NewProviderAsync(payouts: false);
        var owner = MarketplaceApi.On(host, provider.Owner);
        var payouts = $"{Organizations}/{provider.Id}/payouts";

        // Onboarding sends the owner to Stripe's form; until Stripe can pay the account nothing can be booked.
        var started = await (await owner.PostAsync($"{payouts}/onboarding", null)).ReadJsonAsync();
        Assert.Equal("Pending", started.GetProperty("status").GetString());
        Assert.Equal("Stripe", started.GetProperty("processor").GetString());
        Assert.StartsWith("https://connect.stripe.test/setup/acct_test_", started.GetProperty("onboardingUrl").GetString());
        Assert.Equal($"{FakeStripe.ReturnBaseUrl}/business/{provider.Id}/calendar", stripe.CallsTo("/v1/account_links").Single().Form["return_url"]);
        Assert.Equal("Pending", (await owner.GetJsonAsync(payouts)).GetProperty("status").GetString());
        Assert.False((await host.CreateClient().GetJsonAsync($"/v1/services/{provider.ServiceId}/slots")).GetProperty("bookable").GetBoolean());

        // Starting again resumes the same Stripe account instead of opening a second one.
        (await owner.PostAsync($"{payouts}/onboarding", null)).EnsureSuccessStatusCode();
        Assert.Single(stripe.CallsTo("/v1/accounts"));

        // The owner comes back from Stripe's form: the next look asks Stripe and finds the account ready.
        stripe.AccountsReady = true;
        var ready = await owner.GetJsonAsync(payouts);
        Assert.Equal("Ready", ready.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, ready.GetProperty("onboardingUrl").ValueKind);
        var accountCalls = stripe.Calls.Count;
        await owner.GetJsonAsync(payouts);
        Assert.Equal(accountCalls, stripe.Calls.Count); // settled: Stripe is not asked again

        // Checkout creates a hosted session for exactly the quoted total, keyed by the booking.
        var consumer = MarketplaceApi.On(host, api.NewUser(out _));
        var start = (await SlotsAsync(provider, dayOffset: 3, client: consumer))[0];
        var hold = await (await HoldAsync(consumer, await QuoteAsync(consumer, provider), start)).ReadJsonAsync();
        var booking = await (await BookAsync(consumer, hold.GetProperty("id").GetGuid(), Guid.NewGuid().ToString())).ReadJsonAsync();
        var bookingId = booking.GetProperty("id").GetGuid();
        Assert.Equal("PaymentPending", Status(booking));
        var session = stripe.CallsTo("/v1/checkout/sessions").Single();
        Assert.Equal(Total.ToString(), session.Form["line_items[0][price_data][unit_amount]"]);
        Assert.Equal($"booking:{bookingId:N}", session.IdempotencyKey);
        Assert.StartsWith("Tidy up with Booking Test", session.Form["line_items[0][price_data][product_data][name]"]);
        Assert.DoesNotContain(session.Form.Values, value => value.Contains("Example Street")); // the address never goes to the processor

        // Only the customer who booked is told where to pay; the sandbox's stand-in does not exist here.
        var page = await consumer.GetJsonAsync($"/v1/payments/bookings/{bookingId}/page");
        Assert.Equal(("Stripe", $"https://checkout.stripe.test/c/pay/{FakeStripe.SessionId(bookingId.ToString())}"),
            (page.GetProperty("processor").GetString(), page.GetProperty("url").GetString()));
        await (await MarketplaceApi.On(host, api.NewUser(out _)).GetAsync($"/v1/payments/bookings/{bookingId}/page")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await owner.GetAsync($"/v1/payments/bookings/{bookingId}/page")).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.CreateClient().GetAsync($"/v1/payments/bookings/{bookingId}/page")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PayAsync(consumer, bookingId)).StatusCode);

        // Only Stripe's own signature confirms the booking.
        var anonymous = host.CreateClient();
        var sessionId = FakeStripe.SessionId(bookingId.ToString());
        var paid = new { id = sessionId, payment_status = "paid" };
        await (await StripeWebhookAsync(anonymous, FakeStripe.Webhook("checkout.session.completed", paid, secret: WebhookSecret))).ShouldBeProblemAsync(400, "payment.invalid_signature");
        await (await StripeWebhookAsync(anonymous, FakeStripe.Webhook("checkout.session.completed", paid), header: "X-Payment-Signature")).ShouldBeProblemAsync(400, "payment.invalid_signature");
        Assert.Equal("PaymentPending", Status(await consumer.GetJsonAsync($"/v1/bookings/{bookingId}")));

        // Events Stripe sends that mean nothing here are acknowledged and change nothing.
        var declined = await (await StripeWebhookAsync(anonymous, FakeStripe.Webhook("payment_intent.payment_failed", new { id = "pi_test_1" }))).ReadJsonAsync();
        Assert.Equal("Ignored", declined.GetProperty("result").GetString());

        var delivery = FakeStripe.Webhook("checkout.session.completed", paid);
        Assert.Equal("Applied", (await (await StripeWebhookAsync(anonymous, delivery)).ReadJsonAsync()).GetProperty("result").GetString());
        Assert.Equal("Duplicate", (await (await StripeWebhookAsync(anonymous, delivery)).ReadJsonAsync()).GetProperty("result").GetString());
        var confirmed = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Confirmed", "Paid"), (Status(confirmed), PaymentStatus(confirmed)));
        // Paid: there is no page left to send the customer to, and Stripe is not asked.
        var calls = stripe.Calls.Count;
        Assert.Equal(JsonValueKind.Null, (await consumer.GetJsonAsync($"/v1/payments/bookings/{bookingId}/page")).GetProperty("url").ValueKind);
        Assert.Equal(calls, stripe.Calls.Count);

        // Cancelling well ahead returns the whole amount through Stripe, once.
        (await consumer.PostJsonAsync($"/v1/bookings/{bookingId}/cancel", new { reason = "Plans changed" })).EnsureSuccessStatusCode();
        var refund = stripe.CallsTo("/v1/refunds").Single();
        Assert.Equal((Total.ToString(), $"pi_test_{sessionId[8..]}"), (refund.Form["amount"], refund.Form["payment_intent"]));
        Assert.Equal($"cancel:{bookingId}", refund.IdempotencyKey);
        var cancelled = await consumer.GetJsonAsync($"/v1/bookings/{bookingId}");
        Assert.Equal(("Cancelled", "Refunded", Total), (Status(cancelled), PaymentStatus(cancelled), cancelled.GetProperty("refundedAmount").GetInt64()));
    }

    [Fact]
    public async Task When_stripe_is_down_nothing_is_booked_and_the_time_stays_reserved_for_another_try()
    {
        var stripe = new FakeStripe { AccountsReady = true };
        await using var host = api.WithStripe(stripe);
        var provider = await NewProviderAsync(payouts: false);
        (await MarketplaceApi.On(host, provider.Owner).PostAsync($"{Organizations}/{provider.Id}/payouts/onboarding", null)).EnsureSuccessStatusCode();
        Assert.Equal("Ready", (await MarketplaceApi.On(host, provider.Owner).GetJsonAsync($"{Organizations}/{provider.Id}/payouts")).GetProperty("status").GetString());
        // An account with one processor does not make a provider bookable under another.
        Assert.Equal("NotStarted", (await provider.Owner.GetJsonAsync($"{Organizations}/{provider.Id}/payouts")).GetProperty("status").GetString());
        Assert.False((await api.Anonymous().GetJsonAsync($"/v1/services/{provider.ServiceId}/slots")).GetProperty("bookable").GetBoolean());

        var consumer = MarketplaceApi.On(host, api.NewUser(out _));
        var hold = await (await HoldAsync(consumer, await QuoteAsync(consumer, provider), (await SlotsAsync(provider, dayOffset: 3, client: consumer))[0])).ReadJsonAsync();
        var holdId = hold.GetProperty("id").GetGuid();
        var key = Guid.NewGuid().ToString();

        stripe.Down = true;
        await (await BookAsync(consumer, holdId, key)).ShouldBeProblemAsync(502, "payment.processor_unavailable");
        Assert.Equal(0, await DbAsync(db => db.Set<Booking>().CountAsync(b => b.HoldId == holdId)));

        stripe.Down = false;
        var booking = await BookAsync(consumer, holdId, key);
        Assert.Equal(HttpStatusCode.Created, booking.StatusCode);
        var bookingId = (await booking.ReadJsonAsync()).GetProperty("id").GetGuid();
        Assert.Equal(1, await DbAsync(db => db.Set<Payment>().CountAsync(p => p.Processor == "Stripe" && p.BookingId == bookingId)));
    }

    // ---- What cannot be booked -------------------------------------------------------------

    [Fact]
    public async Task A_provider_without_payouts_or_working_hours_cannot_be_booked()
    {
        var noPayouts = await NewProviderAsync(payouts: false);
        var availability = await api.Anonymous().GetJsonAsync($"/v1/services/{noPayouts.ServiceId}/slots");
        Assert.False(availability.GetProperty("bookable").GetBoolean());
        Assert.Contains("not taking online bookings", availability.GetProperty("notBookableReason").GetString());
        Assert.Equal("NotStarted", (await noPayouts.Owner.GetJsonAsync($"{Organizations}/{noPayouts.Id}/payouts")).GetProperty("status").GetString());
        var consumer = api.NewUser(out _);
        await (await HoldAsync(consumer, await QuoteAsync(consumer, noPayouts), DateTimeOffset.UtcNow.AddDays(2))).ShouldBeProblemAsync(409, "booking.not_bookable");

        // Payout onboarding is the owner's to start; once done the service can be booked.
        await (await api.NewUser(out _).PostAsync($"{Organizations}/{noPayouts.Id}/payouts/onboarding", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        Assert.Equal("Ready", (await (await noPayouts.Owner.PostAsync($"{Organizations}/{noPayouts.Id}/payouts/onboarding", null)).ReadJsonAsync()).GetProperty("status").GetString());
        Assert.NotEmpty(await SlotsAsync(noPayouts));

        var noHours = await NewProviderAsync(hours: false);
        var closed = await api.Anonymous().GetJsonAsync($"/v1/services/{noHours.ServiceId}/slots");
        Assert.False(closed.GetProperty("bookable").GetBoolean());
        Assert.Contains("working hours", closed.GetProperty("notBookableReason").GetString());
        await (await api.Anonymous().GetAsync($"/v1/services/{Guid.NewGuid()}/slots")).ShouldBeProblemAsync(404, "resource.not_found");
    }

    [Fact]
    public async Task Holds_need_a_valid_unexpired_quote_and_a_time_that_is_actually_offered()
    {
        var provider = await NewProviderAsync();
        var consumer = api.NewUser(out _);
        var quoteId = await QuoteAsync(consumer, provider);
        var start = (await SlotsAsync(provider, dayOffset: 2))[0];

        await (await HoldAsync(consumer, quoteId, start.AddMinutes(7))).ShouldBeProblemAsync(409, "booking.slot_unavailable");     // not on the grid
        await (await HoldAsync(consumer, quoteId, DateTimeOffset.UtcNow.AddMinutes(30))).ShouldBeProblemAsync(409, "booking.slot_unavailable"); // too soon
        await (await HoldAsync(consumer, quoteId, start.AddDays(90))).ShouldBeProblemAsync(409, "booking.slot_unavailable");       // too far ahead
        await (await HoldAsync(consumer, Guid.NewGuid(), start)).ShouldBeProblemAsync(404, "resource.not_found");
        // Someone else's quote cannot be used.
        await (await HoldAsync(api.NewUser(out _), quoteId, start)).ShouldBeProblemAsync(404, "resource.not_found");

        await DbAsync(db => db.Set<Quote>().Where(q => q.Id == quoteId).ExecuteUpdateAsync(u => u.SetProperty(q => q.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1))));
        await (await HoldAsync(consumer, quoteId, start)).ShouldBeProblemAsync(409, "booking.quote_expired");
    }

    [Fact]
    public async Task The_address_must_be_complete_and_in_the_area_the_price_was_for()
    {
        var provider = await NewProviderAsync();
        var consumer = api.NewUser(out _);
        var hold = await (await HoldAsync(consumer, await QuoteAsync(consumer, provider), (await SlotsAsync(provider, dayOffset: 2))[0])).ReadJsonAsync();
        var holdId = hold.GetProperty("id").GetGuid();

        var incomplete = await (await BookAsync(consumer, holdId, Guid.NewGuid().ToString(), new { line1 = "", city = "Irving" })).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Equal(["address.line1", "address.postalCode", "address.region"], incomplete.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order());

        var elsewhere = await (await BookAsync(consumer, holdId, Guid.NewGuid().ToString(),
            new { line1 = "1 Other Road", city = "Dallas", region = "TX", postalCode = "75204" })).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Contains("This price is for 75038", elsewhere.GetProperty("errors").GetProperty("address.postalCode")[0].GetString());

        // Nothing was booked by the failed attempts; the hold is still good.
        Assert.Equal(HttpStatusCode.Created, (await BookAsync(consumer, holdId, Guid.NewGuid().ToString())).StatusCode);
    }

    // ---- Provider calendar -----------------------------------------------------------------

    [Fact]
    public async Task Working_hours_and_time_off_decide_what_is_offered()
    {
        var provider = await NewProviderAsync(hours: false);
        var calendarUrl = $"{Organizations}/{provider.Id}/calendar";

        // Nine to five, local time.
        var saved = await (await provider.Owner.PutJsonAsync(calendarUrl, Hours(9 * 60, 17 * 60))).ReadJsonAsync();
        Assert.Equal(7, saved.GetProperty("windows").GetArrayLength());
        var availability = await api.Anonymous().GetJsonAsync($"/v1/services/{provider.ServiceId}/slots?days=7");
        Assert.Equal("America/Chicago", availability.GetProperty("timeZoneId").GetString());
        var day = availability.GetProperty("days").EnumerateArray().Skip(2).First();
        var times = day.GetProperty("slots").EnumerateArray().Select(s => s.GetProperty("localTime").GetString()).ToList();
        Assert.Equal(("09:00", "15:30"), (times[0], times[^1])); // a 90 minute job must end by 17:00
        Assert.Equal(14, times.Count);

        // Time off over the first three starts of that day removes exactly those.
        var first = day.GetProperty("slots")[0].GetProperty("startUtc").GetDateTimeOffset();
        var off = await (await provider.Owner.PostJsonAsync($"{calendarUrl}/time-off", new { startUtc = first, endUtc = first.AddMinutes(150), reason = "Dentist" })).ReadJsonAsync();
        var during = (await SlotsAsync(provider, dayOffset: 2)).Where(s => s < first.AddHours(12)).ToList();
        Assert.Equal(first.AddMinutes(150), during[0]);
        Assert.Equal("Dentist", Assert.Single((await provider.Owner.GetJsonAsync(calendarUrl)).GetProperty("timeOff").EnumerateArray()).GetProperty("reason").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await provider.Owner.DeleteAsync($"/v1/provider/time-off/{off.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(first, (await SlotsAsync(provider, dayOffset: 2))[0]);

        // Validation and access.
        var overlapping = new { travelBufferMinutes = 30, windows = new[] { new { day = "Monday", startMinute = 480, endMinute = 720 }, new { day = "Monday", startMinute = 700, endMinute = 900 } } };
        await (await provider.Owner.PutJsonAsync(calendarUrl, overlapping)).ShouldBeProblemAsync(422, "request.invalid");
        await (await provider.Owner.PutJsonAsync(calendarUrl, new { travelBufferMinutes = 999, windows = Array.Empty<object>() })).ShouldBeProblemAsync(422, "request.invalid");
        await (await provider.Owner.PostJsonAsync($"{calendarUrl}/time-off", new { startUtc = first, endUtc = first })).ShouldBeProblemAsync(422, "request.invalid");
        var outsider = api.NewUser(out _);
        await (await outsider.GetAsync(calendarUrl)).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PutJsonAsync(calendarUrl, Hours())).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Seeded_providers_can_be_booked()
    {
        var services = await api.Anonymous().GetJsonAsync("/v1/providers/marias-home-cleaning/services");
        var availability = await api.Anonymous().GetJsonAsync($"/v1/services/{services[0].GetProperty("id").GetGuid()}/slots?days=14");
        Assert.True(availability.GetProperty("bookable").GetBoolean());
        Assert.Contains(availability.GetProperty("days").EnumerateArray(), d => d.GetProperty("slots").GetArrayLength() > 0);
    }
}
