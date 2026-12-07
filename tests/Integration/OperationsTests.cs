using System.Net;
using System.Text.Json;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.IntegrationTests.Support;
using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.Modules.Payments.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 6 acceptance, operations part: an admin can resolve a case, refunds are recorded
/// and (when large) approved by a second admin, the payment ledger reconciles, and what
/// staff do is in the audit log.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OperationsTests(MarketplaceApi api)
{
    private const long Total = BookingScenario.Total;
    private readonly BookingScenario _scenario = new(api);

    private Task<T> DbAsync<T>(Func<Infrastructure.Persistence.MarketplaceDbContext, Task<T>> work) => api.AsActorAsync(actor => actor.BecomeSystem(), work);

    private static string[] Actions(JsonElement audit) => [.. audit.EnumerateArray().Select(e => e.GetProperty("action").GetString()!)];

    private static string[] Kinds(JsonElement reconciliation, Guid bookingId) =>
        [.. reconciliation.GetProperty("findings").EnumerateArray().Where(f => f.GetProperty("bookingId").GetGuid() == bookingId)
            .Select(f => f.GetProperty("kind").GetString()!).Order()];

    // ---- Cases -------------------------------------------------------------------------------
    [Fact]
    public async Task A_reported_problem_is_taken_answered_refunded_and_resolved()
    {
        var provider = await _scenario.NewProviderAsync();
        var booked = await _scenario.ConfirmedBookingAsync(provider);
        var consumer = booked.Consumer;
        var support = await api.SignInAsync("support");
        var admin = await api.SignInAsync("admin");

        // The customer reports a problem with their booking.
        var report = new { bookingId = booked.BookingId, kind = "Quality", description = "Half of the rooms were not cleaned." };
        var opened = await consumer.PostJsonAsync("/v1/cases", report);
        Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
        var mine = await opened.ReadJsonAsync();
        var caseId = mine.GetProperty("id").GetGuid();
        var reference = mine.GetProperty("reference").GetString()!;
        Assert.StartsWith("CS-", reference);
        Assert.Equal(("Open", "Consumer", booked.Reference), (mine.GetProperty("status").GetString(), mine.GetProperty("openedAs").GetString(), mine.GetProperty("bookingReference").GetString()));
        Assert.Equal(JsonValueKind.Null, mine.GetProperty("openedByEmail").ValueKind);

        // One open report per booking and person; nobody else can report on or read it.
        await (await consumer.PostJsonAsync("/v1/cases", report)).ShouldBeProblemAsync(409, "case.already_open");
        await (await api.NewUser(out _).PostJsonAsync("/v1/cases", report)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.NewUser(out _).GetAsync($"/v1/cases/{caseId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await provider.Owner.GetAsync($"/v1/cases/{caseId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await consumer.PostJsonAsync("/v1/cases", new { bookingId = booked.BookingId, kind = "Quality", description = " " })).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().PostJsonAsync("/v1/cases", report)).StatusCode);
        // The provider has its own side of the story, as a separate case.
        var providerCase = await (await provider.Owner.PostJsonAsync("/v1/cases", new { bookingId = booked.BookingId, kind = "Other", description = "The customer was not at home at first." })).ReadJsonAsync();
        Assert.Equal("Provider", providerCase.GetProperty("openedAs").GetString());

        // Staff see it in the queue, with who to contact. Customers cannot look at the queue.
        await (await consumer.GetAsync("/v1/admin/cases")).ShouldBeProblemAsync(403, "auth.forbidden");
        var queue = await support.GetJsonAsync($"/v1/admin/cases?openOnly=true&bookingId={booked.BookingId}");
        Assert.Equal(2, queue.GetArrayLength());
        var queued = queue.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == caseId);
        Assert.Equal((booked.ConsumerEmail, false), (queued.GetProperty("openedByEmail").GetString(), queued.GetProperty("overdue").GetBoolean()));

        // Support takes the case, leaves a note for colleagues and writes to the customer.
        var taken = await (await support.PostAsync($"/v1/admin/cases/{caseId}/take", null)).ReadJsonAsync();
        Assert.Equal(("InProgress", "Sam Support"), (taken.GetProperty("status").GetString(), taken.GetProperty("ownerName").GetString()));
        (await support.PostJsonAsync($"/v1/admin/cases/{caseId}/messages", new { body = "Provider confirms two rooms were skipped.", @internal = true })).EnsureSuccessStatusCode();
        var replied = await (await support.PostJsonAsync($"/v1/admin/cases/{caseId}/messages", new { body = "We are sorry. We will refund part of the price.", @internal = false })).ReadJsonAsync();
        Assert.Equal(2, replied.GetProperty("messages").GetArrayLength());
        Assert.NotEqual(JsonValueKind.Null, replied.GetProperty("firstRespondedAtUtc").ValueKind);
        (await consumer.PostJsonAsync($"/v1/cases/{caseId}/messages", new { body = "Thank you." })).EnsureSuccessStatusCode();

        // The customer reads the reply (from "Support") and their own message, never the note.
        var seen = await consumer.GetJsonAsync($"/v1/cases/{caseId}");
        Assert.Equal([("Support", "We are sorry. We will refund part of the price."), ("Test User", "Thank you.")],
            seen.GetProperty("messages").EnumerateArray().Select(m => (m.GetProperty("authorName").GetString(), m.GetProperty("body").GetString())).ToArray());
        Assert.Equal("Support", seen.GetProperty("ownerName").GetString());

        // Only an admin can return money. The refund is tied to the case and shows on the booking.
        var refund = new { amount = 2500, reason = "Two rooms were not cleaned.", caseId };
        await (await support.PostJsonAsync($"/v1/admin/bookings/{booked.BookingId}/refunds", refund)).ShouldBeProblemAsync(403, "auth.forbidden");
        var issued = await (await admin.PostJsonAsync($"/v1/admin/bookings/{booked.BookingId}/refunds", refund)).ReadJsonAsync();
        Assert.Equal(("Completed", caseId, booked.Reference), (issued.GetProperty("status").GetString(), issued.GetProperty("caseId").GetGuid(), issued.GetProperty("bookingReference").GetString()));
        var booking = await consumer.GetJsonAsync($"/v1/bookings/{booked.BookingId}");
        Assert.Equal(("Confirmed", "PartiallyRefunded", 2500), (booking.GetProperty("status").GetString(), booking.GetProperty("paymentStatus").GetString(), booking.GetProperty("refundedAmount").GetInt64()));

        // Support resolves the case with what was decided.
        await (await support.PostJsonAsync($"/v1/admin/cases/{caseId}/resolve", new { outcome = "Refunded", resolution = "" })).ShouldBeProblemAsync(422, "request.invalid");
        var resolved = await (await support.PostJsonAsync($"/v1/admin/cases/{caseId}/resolve", new { outcome = "Refunded", resolution = "We refunded 25.00 USD for the two rooms." })).ReadJsonAsync();
        Assert.Equal("Resolved", resolved.GetProperty("status").GetString());
        var closed = await consumer.GetJsonAsync($"/v1/cases/{caseId}");
        Assert.Equal(("Resolved", "Refunded", "We refunded 25.00 USD for the two rooms."),
            (closed.GetProperty("status").GetString(), closed.GetProperty("outcome").GetString(), closed.GetProperty("resolution").GetString()));
        await (await consumer.PostJsonAsync($"/v1/cases/{caseId}/messages", new { body = "One more thing" })).ShouldBeProblemAsync(409, "case.closed");
        await (await support.PostAsync($"/v1/admin/cases/{caseId}/take", null)).ShouldBeProblemAsync(409, "case.closed");
        // A new problem with the same booking can be reported once the first is resolved.
        Assert.Equal(HttpStatusCode.Created, (await consumer.PostJsonAsync("/v1/cases", report)).StatusCode);
        Assert.Equal(2, (await consumer.GetJsonAsync("/v1/cases")).GetArrayLength());

        // The customer was told by email at each step, without anything that was written in the case.
        await api.DispatchOutboxAsync();
        var subjects = await api.EmailSubjectsAsync(booked.ConsumerEmail);
        Assert.Contains($"We received your report ({reference})", subjects);
        Assert.Contains($"Support replied to your report ({reference})", subjects);
        Assert.Contains($"Refund of 25.00 USD for booking {booked.Reference}", subjects);
        Assert.Contains($"Your report {reference} is resolved", subjects);
        Assert.DoesNotContain(await api.EmailBodiesAsync(booked.ConsumerEmail), body => body.Contains("rooms"));

        // Everything staff did is in the audit log, with who did it.
        var trail = await support.GetJsonAsync($"/v1/admin/audit?entityType=Case&entityId={caseId}");
        Assert.Equal(["case.resolved", "case.replied", "case.note_added", "case.taken", "case.opened"], Actions(trail));
        Assert.Equal(("Sam Support", "support"), (trail[0].GetProperty("actorName").GetString(), trail[0].GetProperty("actorKind").GetString()));
        var money = await admin.GetJsonAsync($"/v1/admin/audit?entityType=Booking&entityId={booked.BookingId}&action=refund.");
        Assert.Equal(("refund.issued", "Two rooms were not cleaned.", "admin"),
            (money[0].GetProperty("action").GetString(), money[0].GetProperty("reason").GetString(), money[0].GetProperty("actorKind").GetString()));
        await (await consumer.GetAsync("/v1/admin/audit")).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    // ---- Refunds -----------------------------------------------------------------------------
    [Fact]
    public async Task Large_refunds_wait_for_a_second_admin_and_refunds_never_exceed_what_was_paid()
    {
        var provider = await _scenario.NewProviderAsync();
        var booked = await _scenario.ConfirmedBookingAsync(provider);
        var admin = await api.SignInAsync("admin");
        var second = await _scenario.AnotherAdminAsync();
        var refunds = $"/v1/admin/bookings/{booked.BookingId}/refunds";
        var payment = $"/v1/admin/bookings/{booked.BookingId}/payment";

        await (await admin.PostJsonAsync(refunds, new { amount = 0, reason = "Nothing" })).ShouldBeProblemAsync(422, "request.invalid");
        await (await admin.PostJsonAsync(refunds, new { amount = 1000, reason = "" })).ShouldBeProblemAsync(422, "request.invalid");
        await (await admin.PostJsonAsync(refunds, new { amount = Total + 1, reason = "Too much" })).ShouldBeProblemAsync(422, "request.invalid");

        // 60.00 is above the test threshold of 50.00: nothing moves until another admin agrees.
        var waiting = await (await admin.PostJsonAsync(refunds, new { amount = 6000, reason = "Job was cut short." })).ReadJsonAsync();
        var refundId = waiting.GetProperty("id").GetGuid();
        Assert.Equal("PendingApproval", waiting.GetProperty("status").GetString());
        var before = await admin.GetJsonAsync(payment);
        Assert.Equal(("Paid", 0L, Total - 6000, 5000L),
            (before.GetProperty("status").GetString(), before.GetProperty("refundedAmount").GetInt64(), before.GetProperty("refundable").GetInt64(), before.GetProperty("approvalThreshold").GetInt64()));
        Assert.Single((await admin.GetJsonAsync("/v1/admin/refunds?status=PendingApproval")).EnumerateArray(), r => r.GetProperty("id").GetGuid() == refundId);

        // What waits counts against what is left; the admin who asked cannot approve it.
        await (await admin.PostJsonAsync(refunds, new { amount = 4500, reason = "And more" })).ShouldBeProblemAsync(422, "request.invalid");
        await (await admin.PostAsync($"/v1/admin/refunds/{refundId}/approve", null)).ShouldBeProblemAsync(409, "payment.refund_needs_another_admin");
        await (await (await api.SignInAsync("support")).PostAsync($"/v1/admin/refunds/{refundId}/approve", null)).ShouldBeProblemAsync(403, "auth.forbidden");

        var approved = await (await second.PostAsync($"/v1/admin/refunds/{refundId}/approve", null)).ReadJsonAsync();
        Assert.Equal(("Completed", "Second Admin"), (approved.GetProperty("status").GetString(), approved.GetProperty("decidedByName").GetString()));
        await (await second.PostAsync($"/v1/admin/refunds/{refundId}/approve", null)).ShouldBeProblemAsync(409, "resource.conflict");

        // A small refund goes out at once; then nothing is left.
        var rest = await (await admin.PostJsonAsync(refunds, new { amount = 4000, reason = "Goodwill." })).ReadJsonAsync();
        Assert.Equal("Completed", rest.GetProperty("status").GetString());
        await (await admin.PostJsonAsync(refunds, new { amount = 1, reason = "One more cent" })).ShouldBeProblemAsync(409, "payment.not_refundable");
        var after = await admin.GetJsonAsync(payment);
        Assert.Equal(("Refunded", Total, 0L), (after.GetProperty("status").GetString(), after.GetProperty("refundedAmount").GetInt64(), after.GetProperty("refundable").GetInt64()));
        Assert.Equal([Total, -6000L, -4000L], after.GetProperty("ledger").EnumerateArray().Select(l => l.GetProperty("amount").GetInt64()).ToArray());
        Assert.Equal(2, after.GetProperty("refunds").GetArrayLength());

        // Both admins are on record for the large refund.
        var trail = await admin.GetJsonAsync($"/v1/admin/audit?entityType=Booking&entityId={booked.BookingId}&action=refund.");
        Assert.Equal(["refund.issued", "refund.issued", "refund.requested"], Actions(trail));
        var large = JsonDocument.Parse(trail[1].GetProperty("dataJson").GetString()!).RootElement;
        Assert.NotEqual(large.GetProperty("requestedBy").GetGuid(), large.GetProperty("approvedBy").GetGuid());

        // A waiting refund can be turned down (with a reason), also by the admin who asked.
        var other = await _scenario.ConfirmedBookingAsync(provider, slot: 8);
        var turnedDown = (await (await admin.PostJsonAsync($"/v1/admin/bookings/{other.BookingId}/refunds", new { amount = 7000, reason = "Customer asked." })).ReadJsonAsync()).GetProperty("id").GetGuid();
        await (await admin.PostJsonAsync($"/v1/admin/refunds/{turnedDown}/reject", new { reason = "" })).ShouldBeProblemAsync(422, "request.invalid");
        var rejected = await (await admin.PostJsonAsync($"/v1/admin/refunds/{turnedDown}/reject", new { reason = "Asked for the wrong booking." })).ReadJsonAsync();
        Assert.Equal("Rejected", rejected.GetProperty("status").GetString());
        await (await second.PostAsync($"/v1/admin/refunds/{turnedDown}/approve", null)).ShouldBeProblemAsync(409, "resource.conflict");

        // A waiting refund that the customer's own cancellation overtook can no longer be approved.
        var overtaken = (await (await admin.PostJsonAsync($"/v1/admin/bookings/{other.BookingId}/refunds", new { amount = 8000, reason = "Customer asked again." })).ReadJsonAsync()).GetProperty("id").GetGuid();
        (await other.Consumer.PostJsonAsync($"/v1/bookings/{other.BookingId}/cancel", new { reason = "Plans changed" })).EnsureSuccessStatusCode();
        await (await second.PostAsync($"/v1/admin/refunds/{overtaken}/approve", null)).ShouldBeProblemAsync(409, "payment.not_refundable");
        Assert.Equal(Total, (await admin.GetJsonAsync($"/v1/admin/bookings/{other.BookingId}/payment")).GetProperty("refundedAmount").GetInt64());

        // Nothing paid, nothing to refund.
        var unpaid = await _scenario.PendingBookingAsync(provider, slot: 16);
        await (await admin.PostJsonAsync($"/v1/admin/bookings/{unpaid.BookingId}/refunds", new { amount = 100, reason = "Not paid" })).ShouldBeProblemAsync(409, "payment.not_refundable");
    }

    [Fact]
    public async Task Simultaneous_refunds_cannot_return_more_than_was_paid()
    {
        var provider = await _scenario.NewProviderAsync();
        var booked = await _scenario.ConfirmedBookingAsync(provider);
        var admin = await api.SignInAsync("admin");

        // Ten refunds of 30.00 at once on a payment of 100.00: three fit.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            admin.PostJsonAsync($"/v1/admin/bookings/{booked.BookingId}/refunds", new { amount = 3000, reason = $"Attempt {i}" })));
        Assert.Equal(3, attempts.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, attempts.Count(r => (int)r.StatusCode == 422));

        var payment = await admin.GetJsonAsync($"/v1/admin/bookings/{booked.BookingId}/payment");
        Assert.Equal(("PartiallyRefunded", 9000L, 1000L),
            (payment.GetProperty("status").GetString(), payment.GetProperty("refundedAmount").GetInt64(), payment.GetProperty("refundable").GetInt64()));
        Assert.Equal(Total - 9000, payment.GetProperty("ledger").EnumerateArray().Sum(l => l.GetProperty("amount").GetInt64()));
    }

    // ---- Reconciliation ----------------------------------------------------------------------
    [Fact]
    public async Task Reconciliation_passes_honest_books_and_reports_what_does_not_add_up()
    {
        var provider = await _scenario.NewProviderAsync();
        var admin = await api.SignInAsync("admin");
        var support = await api.SignInAsync("support");
        var partly = await _scenario.ConfirmedBookingAsync(provider);
        (await admin.PostJsonAsync($"/v1/admin/bookings/{partly.BookingId}/refunds", new { amount = 2500, reason = "Part of the job." })).EnsureSuccessStatusCode();
        var cancelled = await _scenario.ConfirmedBookingAsync(provider, slot: 8);
        (await cancelled.Consumer.PostJsonAsync($"/v1/bookings/{cancelled.BookingId}/cancel", new { reason = "Plans changed" })).EnsureSuccessStatusCode();
        var unpaid = await _scenario.PendingBookingAsync(provider, slot: 16);
        Guid[] all = [partly.BookingId, cancelled.BookingId, unpaid.BookingId];

        // Honest books: all three were checked and nothing is wrong with them.
        await (await support.PostAsync("/v1/admin/reconciliation/runs", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        var clean = await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync();
        var run = clean.GetProperty("latest");
        Assert.Equal(("manual", 0, false), (run.GetProperty("trigger").GetString(), run.GetProperty("processorChecked").GetInt32(), run.GetProperty("truncated").GetBoolean()));
        Assert.True(run.GetProperty("paymentsChecked").GetInt32() >= 3);
        Assert.True(run.GetProperty("chargedTotal").GetInt64() >= 2 * Total);
        Assert.All(all, id => Assert.Empty(Kinds(clean, id)));

        // Now the books are made wrong behind the application's back, in three different ways.
        await DbAsync(async db =>
        {
            var refundLine = await db.Set<LedgerEntry>().SingleAsync(e => e.BookingId == partly.BookingId && e.Type == LedgerEntryType.Refund);
            refundLine.Amount = -2000;
            (await db.Set<Payment>().SingleAsync(p => p.BookingId == cancelled.BookingId)).Status = PaymentStatus.Paid;
            (await db.Set<Booking>().SingleAsync(b => b.Id == unpaid.BookingId)).Status = BookingStatus.Confirmed;
            return await db.SaveChangesAsync();
        });
        var wrong = await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync();
        Assert.Equal(["LedgerRefund"], Kinds(wrong, partly.BookingId));
        Assert.Equal(["Status"], Kinds(wrong, cancelled.BookingId));
        Assert.Equal(["BookingWithoutPayment"], Kinds(wrong, unpaid.BookingId));
        var finding = wrong.GetProperty("findings").EnumerateArray().Single(f => f.GetProperty("bookingId").GetGuid() == partly.BookingId);
        Assert.Equal((partly.Reference, "The ledger shows 20.00 USD refunded; the payment says 25.00 USD."),
            (finding.GetProperty("bookingReference").GetString(), finding.GetProperty("detail").GetString()));
        Assert.True(wrong.GetProperty("latest").GetProperty("findingCount").GetInt32() >= 3);

        // Support can read the report; customers cannot.
        Assert.Equal(["LedgerRefund"], Kinds(await support.GetJsonAsync("/v1/admin/reconciliation"), partly.BookingId));
        await (await partly.Consumer.GetAsync("/v1/admin/reconciliation")).ShouldBeProblemAsync(403, "auth.forbidden");

        // Put right again, the scheduled run (the system, not a person) finds nothing left for them.
        await DbAsync(async db =>
        {
            (await db.Set<LedgerEntry>().SingleAsync(e => e.BookingId == partly.BookingId && e.Type == LedgerEntryType.Refund)).Amount = -2500;
            (await db.Set<Payment>().SingleAsync(p => p.BookingId == cancelled.BookingId)).Status = PaymentStatus.Refunded;
            (await db.Set<Booking>().SingleAsync(b => b.Id == unpaid.BookingId)).Status = BookingStatus.PaymentPending;
            return await db.SaveChangesAsync();
        });
        await using (var scope = api.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ActorContext>().BecomeSystem();
            await scope.ServiceProvider.GetRequiredService<IReconciliationManager>().RunAsync(CancellationToken.None);
        }
        var again = await admin.GetJsonAsync("/v1/admin/reconciliation");
        Assert.Equal("schedule", again.GetProperty("latest").GetProperty("trigger").GetString());
        Assert.All(all, id => Assert.Empty(Kinds(again, id)));
        Assert.True(again.GetProperty("recentRuns").GetArrayLength() >= 3);
    }

    [Fact]
    public async Task With_stripe_reconciliation_finds_a_missed_webhook_a_dashboard_refund_and_a_dispute()
    {
        var stripe = new FakeStripe { AccountsReady = true };
        await using var host = api.WithStripe(stripe);
        var provider = await _scenario.NewProviderAsync(payouts: false);
        var owner = MarketplaceApi.On(host, provider.Owner);
        (await owner.PostAsync($"{BookingScenario.Organizations}/{provider.Id}/payouts/onboarding", null)).EnsureSuccessStatusCode();
        Assert.Equal("Ready", (await owner.GetJsonAsync($"{BookingScenario.Organizations}/{provider.Id}/payouts")).GetProperty("status").GetString());
        var admin = MarketplaceApi.On(host, await api.SignInAsync("admin"));

        // The customer pays on Stripe's page, but Stripe's webhook never reaches the marketplace.
        var booked = await _scenario.PendingBookingAsync(provider, on: client => MarketplaceApi.On(host, client));
        var sessionId = FakeStripe.SessionId(booked.BookingId.ToString());
        stripe.Pay(sessionId);
        var missed = await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync();
        Assert.Equal(["MissedPayment"], Kinds(missed, booked.BookingId));
        Assert.True(missed.GetProperty("latest").GetProperty("processorChecked").GetInt32() >= 1);
        Assert.Contains(stripe.Calls, call => call.Method == HttpMethod.Get && call.Path == $"/v1/checkout/sessions/{sessionId}");

        // The webhook is sent again from Stripe: booked, and the books agree.
        var (payload, signature) = FakeStripe.Webhook("checkout.session.completed", new { id = sessionId, payment_status = "paid" });
        var delivery = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/payments") { Content = new StringContent(payload) };
        delivery.Headers.Add("Stripe-Signature", signature);
        (await host.CreateClient().SendAsync(delivery)).EnsureSuccessStatusCode();
        Assert.Empty(Kinds(await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync(), booked.BookingId));

        // A refund made on Stripe's dashboard and a chargeback both show up.
        stripe.RefundOnDashboard(sessionId, 1000);
        stripe.Dispute(sessionId);
        var drifted = await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync();
        Assert.Equal(["ProcessorDispute", "ProcessorRefund"], Kinds(drifted, booked.BookingId));

        // A refund issued here goes through Stripe with the request's own key.
        var refund = await (await admin.PostJsonAsync($"/v1/admin/bookings/{booked.BookingId}/refunds", new { amount = 1500, reason = "Late arrival." })).ReadJsonAsync();
        var sent = stripe.CallsTo("/v1/refunds").Single();
        Assert.Equal(("1500", $"refund:{refund.GetProperty("id").GetGuid():N}"), (sent.Form["amount"], sent.IdempotencyKey));

        // When Stripe is down the run still finishes, against the ledger only, and says so.
        stripe.Down = true;
        var offline = await (await admin.PostAsync("/v1/admin/reconciliation/runs", null)).ReadJsonAsync();
        Assert.True(offline.GetProperty("latest").GetProperty("processorUnavailable").GetBoolean());
        Assert.Empty(Kinds(offline, booked.BookingId));
        await (await admin.PostJsonAsync($"/v1/admin/bookings/{booked.BookingId}/refunds", new { amount = 100, reason = "While Stripe is down." })).ShouldBeProblemAsync(502, "payment.processor_unavailable");
        stripe.Down = false;
        Assert.Equal(1500, (await admin.GetJsonAsync($"/v1/admin/bookings/{booked.BookingId}/payment")).GetProperty("refundedAmount").GetInt64());
    }

    // ---- Staff views -------------------------------------------------------------------------
    [Fact]
    public async Task Staff_find_any_booking_see_what_needs_attention_and_an_admin_can_settle_it()
    {
        var provider = await _scenario.NewProviderAsync();
        var booked = await _scenario.ConfirmedBookingAsync(provider);
        var waiting = await _scenario.PendingBookingAsync(provider, slot: 8);
        var support = await api.SignInAsync("support");
        var admin = await api.SignInAsync("admin");

        // Found by reference or id, with who booked.
        foreach (var search in new[] { booked.Reference, booked.Reference[3..].ToLowerInvariant(), booked.BookingId.ToString() })
        {
            var found = Assert.Single((await support.GetJsonAsync($"/v1/admin/bookings?search={search}")).EnumerateArray());
            Assert.Equal((booked.BookingId, booked.ConsumerEmail, "Test User", "None"), (found.GetProperty("booking").GetProperty("id").GetGuid(),
                found.GetProperty("consumerEmail").GetString(), found.GetProperty("consumerName").GetString(), found.GetProperty("attention").GetString()));
        }
        Assert.Empty((await support.GetJsonAsync("/v1/admin/bookings?search=nothing-like-this")).EnumerateArray());
        await (await booked.Consumer.GetAsync("/v1/admin/bookings")).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await provider.Owner.GetAsync($"/v1/admin/bookings/{booked.BookingId}")).ShouldBeProblemAsync(403, "auth.forbidden");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/v1/admin/bookings")).StatusCode);

        // Waiting for payment is one reason to look; a paid job whose time passed unstarted is another.
        var attention = $"/v1/admin/bookings?attentionOnly=true&providerId={provider.Id}";
        Assert.Equal([(waiting.BookingId, "AwaitingPayment")],
            (await support.GetJsonAsync(attention)).EnumerateArray().Select(b => (b.GetProperty("booking").GetProperty("id").GetGuid(), b.GetProperty("attention").GetString())).ToArray());
        await DbAsync(async db =>
        {
            var row = await db.Set<Booking>().SingleAsync(b => b.Id == booked.BookingId);
            (row.StartUtc, row.EndUtc) = (row.StartUtc.AddDays(-30), row.EndUtc.AddDays(-30));
            return await db.SaveChangesAsync();
        });
        Assert.Equal("NotStarted", (await support.GetJsonAsync($"/v1/admin/bookings/{booked.BookingId}")).GetProperty("attention").GetString());
        Assert.Single((await support.GetJsonAsync($"/v1/admin/bookings?attention=NotStarted&providerId={provider.Id}")).EnumerateArray());
        Assert.Equal(2, (await support.GetJsonAsync(attention)).GetArrayLength());
        Assert.Single((await support.GetJsonAsync($"/v1/admin/bookings?status=PaymentPending&providerId={provider.Id}")).EnumerateArray());

        // An admin (not support) closes the job the provider left open, with a recorded reason.
        var complete = $"/v1/admin/bookings/{booked.BookingId}/complete";
        await (await support.PostJsonAsync(complete, new { reason = "Provider confirmed by phone." })).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await admin.PostJsonAsync(complete, new { reason = "" })).ShouldBeProblemAsync(422, "request.invalid");
        var done = await (await admin.PostJsonAsync(complete, new { reason = "Provider confirmed by phone." })).ReadJsonAsync();
        Assert.Equal(("Completed", "None"), (done.GetProperty("booking").GetProperty("status").GetString(), done.GetProperty("attention").GetString()));
        await (await admin.PostJsonAsync(complete, new { reason = "Again" })).ShouldBeProblemAsync(409, "booking.invalid_transition");
        var trail = await admin.GetJsonAsync($"/v1/admin/audit?entityType=Booking&entityId={booked.BookingId}&action=booking.completed");
        Assert.Equal(("Provider confirmed by phone.", "admin"), (trail[0].GetProperty("reason").GetString(), trail[0].GetProperty("actorKind").GetString()));

        // A job that was started and went wrong: only staff can still cancel it, and the customer is refunded.
        var started = await _scenario.ConfirmedBookingAsync(provider, slot: 16);
        (await provider.Owner.PostAsync($"/v1/provider/bookings/{started.BookingId}/start", null)).EnsureSuccessStatusCode();
        await (await started.Consumer.PostJsonAsync($"/v1/bookings/{started.BookingId}/cancel", new { reason = "Too late" })).ShouldBeProblemAsync(409, "booking.invalid_transition");
        var stopped = await (await admin.PostJsonAsync($"/v1/bookings/{started.BookingId}/cancel", new { reason = "Provider left after ten minutes." })).ReadJsonAsync();
        Assert.Equal(("Cancelled", "Refunded"), (stopped.GetProperty("status").GetString(), stopped.GetProperty("paymentStatus").GetString()));
        Assert.Equal("RecentlyCancelled", (await support.GetJsonAsync($"/v1/admin/bookings/{started.BookingId}")).GetProperty("attention").GetString());
    }

    [Fact]
    public async Task Staff_read_requests_feature_flags_and_can_retry_events_that_were_set_aside()
    {
        var support = await api.SignInAsync("support");
        var admin = await api.SignInAsync("admin");
        var somebody = api.NewUser(out _);

        Assert.Equal(JsonValueKind.Array, (await support.GetJsonAsync("/v1/admin/requests?status=Open&limit=5")).ValueKind);
        await (await somebody.GetAsync("/v1/admin/requests")).ShouldBeProblemAsync(403, "auth.forbidden");

        var flags = await support.GetJsonAsync("/v1/admin/feature-flags");
        Assert.Contains(flags.EnumerateArray(), f => f.GetProperty("name").GetString() == "CustomerRequests" && f.GetProperty("enabled").GetBoolean());
        await (await somebody.GetAsync("/v1/admin/feature-flags")).ShouldBeProblemAsync(403, "auth.forbidden");

        // An event nobody could deliver was set aside; an admin puts it back in the queue.
        var eventId = Guid.CreateVersion7();
        await DbAsync(async db =>
        {
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = eventId, Type = "test.nothing_listens", PayloadJson = "{}", OccurredAtUtc = DateTimeOffset.UtcNow.AddHours(-2),
                Attempts = 3, LastError = "HttpRequestException", DeadLetteredAtUtc = DateTimeOffset.UtcNow.AddHours(-1),
            });
            return await db.SaveChangesAsync();
        });
        var setAside = Assert.Single((await support.GetJsonAsync("/v1/admin/outbox/dead-letters")).EnumerateArray(), d => d.GetProperty("id").GetGuid() == eventId);
        Assert.Equal(("test.nothing_listens", 3, "HttpRequestException"),
            (setAside.GetProperty("type").GetString(), setAside.GetProperty("attempts").GetInt32(), setAside.GetProperty("lastError").GetString()));
        await (await support.PostAsync($"/v1/admin/outbox/dead-letters/{eventId}/retry", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/v1/admin/outbox/dead-letters/{eventId}/retry", null)).StatusCode);
        Assert.DoesNotContain((await support.GetJsonAsync("/v1/admin/outbox/dead-letters")).EnumerateArray(), d => d.GetProperty("id").GetGuid() == eventId);
        await (await admin.PostAsync($"/v1/admin/outbox/dead-letters/{eventId}/retry", null)).ShouldBeProblemAsync(404, "resource.not_found");
        await api.DispatchOutboxAsync();
        Assert.NotNull(await DbAsync(db => db.Set<OutboxMessage>().Where(m => m.Id == eventId).Select(m => m.ProcessedAtUtc).SingleAsync()));

        // The audit log pages backwards and filters by who did what.
        var retried = await admin.GetJsonAsync($"/v1/admin/audit?entityType=OutboxEvent&entityId={eventId}");
        Assert.Equal(["outbox.retried"], Actions(retried));
        var page = await admin.GetJsonAsync("/v1/admin/audit?limit=2");
        Assert.Equal(2, page.GetArrayLength());
        var older = await admin.GetJsonAsync($"/v1/admin/audit?limit=2&beforeId={page[1].GetProperty("id").GetInt64()}");
        Assert.All(older.EnumerateArray(), e => Assert.True(e.GetProperty("id").GetInt64() < page[1].GetProperty("id").GetInt64()));
        await (await admin.GetAsync($"/v1/admin/audit?entityId={eventId}")).ShouldBeProblemAsync(422, "request.invalid");
    }
}
