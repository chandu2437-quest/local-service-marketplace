using System.Net;
using System.Text.Json;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.IntegrationTests.Support;
using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.DataObjects;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 5 acceptance: a request reaches a few qualified providers, receives offers, and
/// only one offer can ever be accepted. Each test works in its own category, so the
/// providers of other tests and the sample data are never matched. The test host invites
/// three providers at first and five at most.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RequestTests(MarketplaceApi api)
{
    private const string Organizations = "/v1/provider/organizations";
    private const string Irving = "75038";
    private static readonly object Address = new { line1 = "12 Example Street", line2 = (string?)null, city = "Irving", region = "TX", postalCode = Irving };

    private sealed record Provider(HttpClient Owner, string OwnerEmail, Guid Id, Guid ServiceId, string Name);

    private static object Hours() => new
    {
        travelBufferMinutes = 30,
        windows = Enum.GetNames<DayOfWeek>().Select(day => new { day, startMinute = 0, endMinute = 24 * 60 }).ToArray(),
    };

    /// <summary>A category priced by quote only: its services have no instant price, so a request is the way to get one.</summary>
    private async Task<Guid> NewCategoryAsync()
    {
        var admin = await api.SignInAsync("admin");
        var category = await (await admin.PostJsonAsync("/v1/admin/categories",
            new { name = "Fence repair", slug = $"fence-{Guid.NewGuid():N}"[..22], status = "Active" })).ReadJsonAsync();
        var categoryId = category.GetProperty("id").GetGuid();
        (await admin.PostJsonAsync($"/v1/admin/categories/{categoryId}/schemas", new
        {
            pricingModelKey = "quote",
            inputSchema = new { fields = new object[] { new { key = "description", label = "Describe the job", type = "text", required = true } } },
        })).EnsureSuccessStatusCode();
        return categoryId;
    }

    /// <summary>An approved business near Irving with a published service in the category, working hours and (unless said otherwise) payouts.</summary>
    private async Task<Provider> NewProviderAsync(Guid? categoryId, string postalCode = Irving, int radiusKm = 10, bool payouts = true)
    {
        var owner = api.NewUser(out var email);
        var name = $"Request Test {Guid.NewGuid():N}"[..26];
        var provider = await (await owner.PostJsonAsync(Organizations, new { typeKey = "organization", displayName = name, timeZoneId = "America/Chicago" })).ReadJsonAsync();
        var id = provider.GetProperty("id").GetGuid();
        (await owner.PutJsonAsync($"{Organizations}/{id}", new
        {
            displayName = name, about = "A fictional business for request tests.", timeZoneId = "America/Chicago",
            rowVersion = provider.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/service-area", new { postalCode, serviceRadiusKm = radiusKm })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/verification", new { legalName = "Request Test LLC (fictional)" })).EnsureSuccessStatusCode();
        // Without a service of the tested category the business still needs one to be approved.
        var serviceCategory = categoryId ?? await NewCategoryAsync();
        var service = await (await owner.PostJsonAsync($"{Organizations}/{id}/services",
            new { categoryId = serviceCategory, name = "Fence mending", description = "A fictional service.", durationMinutes = 60 })).ReadJsonAsync();
        var serviceId = service.GetProperty("summary").GetProperty("id").GetGuid();
        (await owner.PostAsync($"/v1/provider/services/{serviceId}/publish", null)).EnsureSuccessStatusCode();
        (await owner.PostAsync($"{Organizations}/{id}/submit", null)).EnsureSuccessStatusCode();
        (await (await api.SignInAsync("admin")).PostJsonAsync($"/v1/admin/providers/{id}/review", new { decision = "Approve", reason = "Checked for a test." })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{id}/calendar", Hours())).EnsureSuccessStatusCode();
        if (payouts) (await owner.PostAsync($"{Organizations}/{id}/payouts/onboarding", null)).EnsureSuccessStatusCode();
        return new Provider(owner, email, id, serviceId, name);
    }

    private static Task<HttpResponseMessage> PostRequestAsync(HttpClient consumer, Guid categoryId, string description = "Three fence panels blew down and need replacing.") =>
        consumer.PostJsonAsync("/v1/requests", new
        {
            categoryId, description, location = Irving, preferredDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)),
            budgetMin = 10000, budgetMax = 20000,
        });

    private static Task<HttpResponseMessage> OfferAsync(Provider provider, Guid requestId, long amount = 15000, int validHours = 72, int? durationMinutes = null) =>
        provider.Owner.PostJsonAsync($"/v1/requests/{requestId}/offers", new
        {
            providerId = provider.Id, serviceId = provider.ServiceId, amount, durationMinutes,
            included = "Three new panels, posts checked, old panels taken away.", exclusions = "Painting.",
            validUntilUtc = DateTimeOffset.UtcNow.AddHours(validHours),
        });

    private static async Task<Guid> OfferIdAsync(Provider provider, Guid requestId, long amount = 15000)
    {
        var response = await OfferAsync(provider, requestId, amount);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("offer").GetProperty("id").GetGuid();
    }

    private Task<T> DbAsync<T>(Func<Infrastructure.Persistence.MarketplaceDbContext, Task<T>> work) => api.AsActorAsync(actor => actor.BecomeSystem(), work);

    private static string Status(JsonElement element) => element.GetProperty("status").GetString()!;

    private static Dictionary<Guid, string> OfferStatuses(JsonElement request) =>
        request.GetProperty("offers").EnumerateArray().ToDictionary(o => o.GetProperty("id").GetGuid(), Status);

    /// <summary>The providers invited to a request, among the given ones.</summary>
    private async Task<List<Provider>> InvitedAsync(Guid requestId, IEnumerable<Provider> providers)
    {
        var ids = await DbAsync(db => db.Set<RequestMatch>().Where(m => m.RequestId == requestId).Select(m => m.ProviderId).ToListAsync());
        return [.. providers.Where(p => ids.Contains(p.Id))];
    }

    // ---- Acceptance: only one accepted offer ------------------------------------------------

    [Fact]
    public async Task A_request_gets_offers_and_exactly_one_can_be_accepted_booked_and_paid()
    {
        var categoryId = await NewCategoryAsync();
        var providers = new List<Provider>();
        for (var i = 0; i < 4; i++) providers.Add(await NewProviderAsync(categoryId));
        var elsewhere = await NewProviderAsync(categoryId, postalCode: "76011", radiusKm: 5); // Arlington, too far from Irving
        var otherTrade = await NewProviderAsync(categoryId: null);
        await api.DispatchOutboxAsync(); // clear what the set-up queued

        var consumer = api.NewUser(out var consumerEmail);
        var created = await PostRequestAsync(consumer, categoryId);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = await created.ReadJsonAsync();
        var requestId = request.GetProperty("id").GetGuid();
        Assert.Equal(("Matched", 3, "Irving", Irving), (Status(request), request.GetProperty("invitedProviders").GetInt32(),
            request.GetProperty("city").GetString(), request.GetProperty("postalCode").GetString()));
        Assert.StartsWith("RQ-", request.GetProperty("reference").GetString());

        // Three of the four qualified businesses are invited; never the one out of reach or in another trade.
        var invited = await InvitedAsync(requestId, [.. providers, elsewhere, otherTrade]);
        Assert.Equal(3, invited.Count);
        Assert.DoesNotContain(elsewhere, invited);
        Assert.DoesNotContain(otherTrade, invited);
        var notInvited = providers.Single(p => !invited.Contains(p));
        await (await notInvited.Owner.GetAsync($"{Organizations}/{notInvited.Id}/opportunities/{requestId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await OfferAsync(notInvited, requestId)).ShouldBeProblemAsync(404, "resource.not_found");

        // An invited business sees what is wanted and roughly where, and nothing about who asked.
        var (first, second, third) = (invited[0], invited[1], invited[2]);
        var opportunity = await first.Owner.GetAsync($"{Organizations}/{first.Id}/opportunities/{requestId}");
        var opportunityText = await opportunity.Content.ReadAsStringAsync();
        Assert.Contains("fence panels", opportunityText);
        Assert.DoesNotContain(consumerEmail, opportunityText);
        Assert.DoesNotContain("consumer", opportunityText, StringComparison.OrdinalIgnoreCase);
        var listed = await first.Owner.GetJsonAsync($"{Organizations}/{first.Id}/opportunities");
        Assert.Equal(requestId, listed.EnumerateArray().Single().GetProperty("requestId").GetGuid());
        Assert.True(listed[0].GetProperty("canOffer").GetBoolean());
        Assert.Equal(first.ServiceId, listed[0].GetProperty("services")[0].GetProperty("id").GetGuid());

        // Other people cannot read the request; someone who is not the owner cannot offer.
        await (await api.NewUser(out _).GetAsync($"/v1/requests/{requestId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await first.Owner.GetAsync($"/v1/requests/{requestId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.NewUser(out _).PostJsonAsync($"/v1/requests/{requestId}/offers", new { providerId = first.Id, serviceId = first.ServiceId, amount = 1 }))
            .ShouldBeProblemAsync(403, "auth.forbidden");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync($"/v1/requests/{requestId}")).StatusCode);

        // Each invited owner is told once.
        await api.DispatchOutboxAsync();
        foreach (var provider in invited)
            Assert.Single(await api.EmailSubjectsAsync(provider.OwnerEmail), subject => subject.StartsWith("New request near you: Fence repair in Irving"));
        Assert.DoesNotContain(await api.EmailSubjectsAsync(notInvited.OwnerEmail), subject => subject.StartsWith("New request"));
        Assert.DoesNotContain(await api.EmailBodiesAsync(first.OwnerEmail), body => body.Contains(consumerEmail));

        // Offers must be complete and chargeable.
        var invalid = await (await first.Owner.PostJsonAsync($"/v1/requests/{requestId}/offers",
            new { providerId = first.Id, serviceId = second.ServiceId, amount = 0, validUntilUtc = DateTimeOffset.UtcNow.AddMinutes(5) })).ShouldBeProblemAsync(422, "request.invalid");
        foreach (var field in new[] { "serviceId", "amount", "included", "validUntilUtc" }) Assert.True(invalid.GetProperty("errors").TryGetProperty(field, out _), field);

        var offerA = await OfferIdAsync(first, requestId, 15000);
        var offerB = await OfferIdAsync(second, requestId, 12500);
        await (await OfferAsync(first, requestId)).ShouldBeProblemAsync(409, "offer.already_sent");
        request = await consumer.GetJsonAsync($"/v1/requests/{requestId}");
        Assert.Equal("OffersReceived", Status(request));
        Assert.Equal(2, request.GetProperty("offers").GetArrayLength());
        // A provider sees only its own offer, not its competitor's.
        Assert.DoesNotContain("12500", await (await first.Owner.GetAsync($"{Organizations}/{first.Id}/opportunities/{requestId}")).Content.ReadAsStringAsync());

        await api.DispatchOutboxAsync();
        Assert.Equal(2, (await api.EmailSubjectsAsync(consumerEmail)).Count(subject => subject == "You have an offer for your Fence repair"));

        // Accepting both offers many times at once: one offer wins, and it is the same one every time.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => consumer.PostAsync($"/v1/offers/{(i % 2 == 0 ? offerA : offerB)}/accept", null)));
        Assert.All(attempts, attempt => Assert.Contains(attempt.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Contains(attempts, attempt => attempt.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, await DbAsync(db => db.Set<Offer>().CountAsync(o => o.RequestId == requestId && o.Status == OfferStatus.Accepted)));
        request = await consumer.GetJsonAsync($"/v1/requests/{requestId}");
        Assert.Equal("Accepted", Status(request));
        var accepted = request.GetProperty("offers").EnumerateArray().Single(o => Status(o) == "Accepted");
        var acceptedId = accepted.GetProperty("id").GetGuid();
        var (winner, loser, loserOffer) = acceptedId == offerA ? (first, second, offerB) : (second, first, offerA);
        await (await consumer.PostAsync($"/v1/offers/{loserOffer}/accept", null)).ShouldBeProblemAsync(409, "offer.already_accepted");
        // Accepting the accepted offer again changes nothing and gives the same price to book with.
        var quoteId = accepted.GetProperty("quoteId").GetGuid();
        var again = await (await consumer.PostAsync($"/v1/offers/{acceptedId}/accept", null)).ReadJsonAsync();
        Assert.Equal(quoteId, again.GetProperty("offers").EnumerateArray().Single(o => Status(o) == "Accepted").GetProperty("quoteId").GetGuid());
        Assert.Equal(1, await DbAsync(db => db.Set<Marketplace.Modules.Pricing.DataObjects.Quote>().CountAsync(q => q.SourceOfferId == acceptedId)));
        // An accepted offer can no longer be changed by the provider, and nobody new can offer.
        await (await winner.Owner.PostAsync($"{Organizations}/{winner.Id}/offers/{acceptedId}/withdraw", null)).ShouldBeProblemAsync(409, "offer.not_available");
        await (await OfferAsync(third, requestId)).ShouldBeProblemAsync(409, "request.not_open");
        await (await consumer.PostAsync($"/v1/requests/{requestId}/withdraw", null)).ShouldBeProblemAsync(409, "request.not_open");

        // The accepted price is a quote for exactly the offered amount, bookable although the service is quote-only.
        var amount = accepted.GetProperty("amount").GetInt64();
        var quote = await consumer.GetJsonAsync($"/v1/quotes/{quoteId}");
        Assert.Equal(amount, quote.GetProperty("total").GetInt64());
        await (await api.NewUser(out _).GetAsync($"/v1/quotes/{quoteId}")).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.False((await consumer.GetJsonAsync($"/v1/services/{winner.ServiceId}/slots")).GetProperty("bookable").GetBoolean());
        var availability = await consumer.GetJsonAsync($"/v1/services/{winner.ServiceId}/slots?days=14&quoteId={quoteId}");
        Assert.True(availability.GetProperty("bookable").GetBoolean());
        var start = availability.GetProperty("days").EnumerateArray().Skip(3).SelectMany(d => d.GetProperty("slots").EnumerateArray()).First().GetProperty("startUtc").GetDateTimeOffset();

        var hold = await (await consumer.PostJsonAsync("/v1/holds", new { quoteId, startUtc = start })).ReadJsonAsync();
        var bookingRequest = new HttpRequestMessage(HttpMethod.Post, "/v1/bookings")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { holdId = hold.GetProperty("id").GetGuid(), address = Address }, options: MarketplaceApi.Json),
        };
        bookingRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var booking = await (await consumer.SendAsync(bookingRequest)).ReadJsonAsync();
        var bookingId = booking.GetProperty("id").GetGuid();
        Assert.Equal((amount, "PaymentPending"), (booking.GetProperty("total").GetInt64(), Status(booking)));
        // Until the payment is confirmed the request is only accepted, and the other offer stays open.
        Assert.Equal("Sent", OfferStatuses(await consumer.GetJsonAsync($"/v1/requests/{requestId}"))[loserOffer]);

        (await consumer.PostJsonAsync($"/v1/payments/sandbox/bookings/{bookingId}/simulate", new { outcome = "succeeded" })).EnsureSuccessStatusCode();
        await api.DispatchOutboxAsync();
        await api.DispatchOutboxAsync(); // the closing of the other offer is announced by a follow-up event

        request = await consumer.GetJsonAsync($"/v1/requests/{requestId}");
        Assert.Equal("Booked", Status(request));
        Assert.Equal(("Accepted", "Closed"), (OfferStatuses(request)[acceptedId], OfferStatuses(request)[loserOffer]));
        await (await consumer.PostAsync($"/v1/offers/{acceptedId}/release", null)).ShouldBeProblemAsync(409, "offer.not_available");

        // Everyone concerned was told, once, and nothing private went out.
        Assert.Single(await api.EmailSubjectsAsync(consumerEmail), subject => subject.StartsWith("Booking confirmed: Fence mending with"));
        Assert.Single(await api.EmailSubjectsAsync(winner.OwnerEmail), subject => subject.StartsWith("Your offer was accepted"));
        Assert.Single(await api.EmailSubjectsAsync(winner.OwnerEmail), subject => subject.StartsWith("New booking: Fence mending"));
        Assert.Single(await api.EmailSubjectsAsync(loser.OwnerEmail), subject => subject.EndsWith("is closed"));
        foreach (var mailbox in new[] { consumerEmail, winner.OwnerEmail, loser.OwnerEmail })
            Assert.DoesNotContain(await api.EmailBodiesAsync(mailbox), body => body.Contains("Example Street"));
        var counts = (await api.EmailCountAsync(consumerEmail), await api.EmailCountAsync(winner.OwnerEmail), await api.EmailCountAsync(loser.OwnerEmail));
        Assert.Equal(0, await api.DispatchOutboxAsync());
        Assert.Equal(counts, (await api.EmailCountAsync(consumerEmail), await api.EmailCountAsync(winner.OwnerEmail), await api.EmailCountAsync(loser.OwnerEmail)));
    }

    [Fact]
    public async Task Releasing_the_accepted_offer_stops_its_price_being_booked_and_lets_another_be_accepted()
    {
        var categoryId = await NewCategoryAsync();
        var (one, two) = (await NewProviderAsync(categoryId), await NewProviderAsync(categoryId));
        var consumer = api.NewUser(out _);
        var requestId = (await (await PostRequestAsync(consumer, categoryId)).ReadJsonAsync()).GetProperty("id").GetGuid();
        var (offerOne, offerTwo) = (await OfferIdAsync(one, requestId, 9000), await OfferIdAsync(two, requestId, 11000));

        var accepted = await (await consumer.PostAsync($"/v1/offers/{offerOne}/accept", null)).ReadJsonAsync();
        var quoteOne = accepted.GetProperty("offers").EnumerateArray().Single(o => Status(o) == "Accepted").GetProperty("quoteId").GetGuid();
        var start = (await consumer.GetJsonAsync($"/v1/services/{one.ServiceId}/slots?days=14&quoteId={quoteOne}"))
            .GetProperty("days").EnumerateArray().Skip(3).SelectMany(d => d.GetProperty("slots").EnumerateArray()).First().GetProperty("startUtc").GetDateTimeOffset();

        // Only the consumer who asked can release, and only the accepted offer.
        await (await api.NewUser(out _).PostAsync($"/v1/offers/{offerOne}/release", null)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await consumer.PostAsync($"/v1/offers/{offerTwo}/release", null)).ShouldBeProblemAsync(409, "offer.not_available");
        var released = await (await consumer.PostAsync($"/v1/offers/{offerOne}/release", null)).ReadJsonAsync();
        Assert.Equal(("OffersReceived", "Sent"), (Status(released), OfferStatuses(released)[offerOne]));
        Assert.All(released.GetProperty("offers").EnumerateArray(), offer => Assert.Equal(JsonValueKind.Null, offer.GetProperty("quoteId").ValueKind));

        // The released price can no longer be turned into a booking.
        await (await consumer.PostJsonAsync("/v1/holds", new { quoteId = quoteOne, startUtc = start })).ShouldBeProblemAsync(409, "booking.not_bookable");

        // Another offer can now be accepted; and going back to the first gives its original frozen price.
        var second = await (await consumer.PostAsync($"/v1/offers/{offerTwo}/accept", null)).ReadJsonAsync();
        Assert.Equal(("Accepted", "Accepted", "Sent"), (Status(second), OfferStatuses(second)[offerTwo], OfferStatuses(second)[offerOne]));
        (await consumer.PostAsync($"/v1/offers/{offerTwo}/release", null)).EnsureSuccessStatusCode();
        var back = await (await consumer.PostAsync($"/v1/offers/{offerOne}/accept", null)).ReadJsonAsync();
        Assert.Equal(quoteOne, back.GetProperty("offers").EnumerateArray().Single(o => Status(o) == "Accepted").GetProperty("quoteId").GetGuid());
        Assert.Equal(HttpStatusCode.Created, (await consumer.PostJsonAsync("/v1/holds", new { quoteId = quoteOne, startUtc = start })).StatusCode);
    }

    // ---- Matching -----------------------------------------------------------------------------

    [Fact]
    public async Task An_unanswered_request_is_widened_to_more_providers_then_expires_and_closes_its_offers()
    {
        var categoryId = await NewCategoryAsync();
        var providers = new List<Provider>();
        for (var i = 0; i < 6; i++) providers.Add(await NewProviderAsync(categoryId));
        var consumer = api.NewUser(out _);
        var requestId = (await (await PostRequestAsync(consumer, categoryId)).ReadJsonAsync()).GetProperty("id").GetGuid();
        var firstRound = await InvitedAsync(requestId, providers);
        Assert.Equal(3, firstRound.Count);

        // Nothing happens while the first businesses still have time to answer.
        await api.SweepRequestsAsync();
        Assert.Equal(3, (await InvitedAsync(requestId, providers)).Count);

        // A day without an offer: more businesses are invited, up to the limit of five, and told.
        await DbAsync(db => db.Set<ServiceRequest>().Where(r => r.Id == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.LastMatchedAtUtc, DateTimeOffset.UtcNow.AddHours(-25))));
        await api.SweepRequestsAsync();
        var secondRound = await InvitedAsync(requestId, providers);
        Assert.Equal(5, secondRound.Count);
        Assert.All(firstRound, provider => Assert.Contains(provider, secondRound));
        await api.DispatchOutboxAsync();
        foreach (var provider in secondRound) Assert.Single(await api.EmailSubjectsAsync(provider.OwnerEmail), subject => subject.StartsWith("New request near you"));
        await DbAsync(db => db.Set<ServiceRequest>().Where(r => r.Id == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.LastMatchedAtUtc, DateTimeOffset.UtcNow.AddHours(-25))));
        await api.SweepRequestsAsync();
        Assert.Equal(5, (await InvitedAsync(requestId, providers)).Count);

        // Once an offer is in, nobody else is invited.
        var offerId = await OfferIdAsync(secondRound[4], requestId);
        Assert.Equal("OffersReceived", Status(await consumer.GetJsonAsync($"/v1/requests/{requestId}")));

        // The deadline passes: the request expires, its open offer closes, and it leaves the provider's list of things to do.
        await DbAsync(db => db.Set<ServiceRequest>().Where(r => r.Id == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Equal(1, await api.SweepRequestsAsync());
        var expired = await consumer.GetJsonAsync($"/v1/requests/{requestId}");
        Assert.Equal(("Expired", "Closed", false), (Status(expired), OfferStatuses(expired)[offerId], expired.GetProperty("canWithdraw").GetBoolean()));
        await (await consumer.PostAsync($"/v1/offers/{offerId}/accept", null)).ShouldBeProblemAsync(409, "request.not_open");
        await (await OfferAsync(secondRound[0], requestId)).ShouldBeProblemAsync(409, "request.not_open");
        Assert.Empty((await secondRound[0].Owner.GetJsonAsync($"{Organizations}/{secondRound[0].Id}/opportunities")).EnumerateArray());
        Assert.Single((await secondRound[4].Owner.GetJsonAsync($"{Organizations}/{secondRound[4].Id}/opportunities")).EnumerateArray());
    }

    [Fact]
    public async Task A_request_nobody_can_serve_yet_stays_open_and_is_matched_when_a_provider_appears()
    {
        var categoryId = await NewCategoryAsync();
        var consumer = api.NewUser(out _);
        var request = await (await PostRequestAsync(consumer, categoryId)).ReadJsonAsync();
        var requestId = request.GetProperty("id").GetGuid();
        Assert.Equal(("Open", 0), (Status(request), request.GetProperty("invitedProviders").GetInt32()));

        // A consumer who also runs a business in that trade is never invited to their own request.
        var ownBusiness = await NewProviderAsync(categoryId);
        var own = await (await PostRequestAsync(ownBusiness.Owner, categoryId)).ReadJsonAsync();
        Assert.Equal(0, own.GetProperty("invitedProviders").GetInt32());

        await DbAsync(db => db.Set<ServiceRequest>().Where(r => r.Id == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.LastMatchedAtUtc, DateTimeOffset.UtcNow.AddHours(-25))));
        await api.SweepRequestsAsync();
        Assert.Equal(("Matched", 1), (Status(await consumer.GetJsonAsync($"/v1/requests/{requestId}")),
            (await consumer.GetJsonAsync($"/v1/requests/{requestId}")).GetProperty("invitedProviders").GetInt32()));
    }

    // ---- Lifecycle ----------------------------------------------------------------------------

    [Fact]
    public async Task Offers_can_be_declined_withdrawn_and_expire_and_a_request_can_be_withdrawn()
    {
        var categoryId = await NewCategoryAsync();
        var (one, two, three) = (await NewProviderAsync(categoryId), await NewProviderAsync(categoryId), await NewProviderAsync(categoryId));
        var unpaid = await NewProviderAsync(categoryId, payouts: false);
        var consumer = api.NewUser(out _);
        var requestId = (await (await PostRequestAsync(consumer, categoryId)).ReadJsonAsync()).GetProperty("id").GetGuid();
        Assert.Equal(requestId, (await consumer.GetJsonAsync("/v1/requests"))[0].GetProperty("id").GetGuid());

        // A business that cannot take payments cannot send an offer the customer could not book.
        if ((await InvitedAsync(requestId, [unpaid])).Count == 1) await (await OfferAsync(unpaid, requestId)).ShouldBeProblemAsync(409, "offer.provider_not_ready");

        var invited = await InvitedAsync(requestId, [one, two, three]);
        Assert.True(invited.Count >= 2);
        var (a, b) = (invited[0], invited[1]);

        // The provider takes an offer back and sends a better one.
        var firstOffer = await OfferIdAsync(a, requestId, 20000);
        await (await b.Owner.PostAsync($"{Organizations}/{b.Id}/offers/{firstOffer}/withdraw", null)).ShouldBeProblemAsync(404, "resource.not_found");
        var withdrawn = await (await a.Owner.PostAsync($"{Organizations}/{a.Id}/offers/{firstOffer}/withdraw", null)).ReadJsonAsync();
        Assert.Equal(("Withdrawn", true), (Status(withdrawn.GetProperty("offer")), withdrawn.GetProperty("canOffer").GetBoolean()));
        Assert.Equal("Matched", Status(await consumer.GetJsonAsync($"/v1/requests/{requestId}")));
        await (await consumer.PostAsync($"/v1/offers/{firstOffer}/accept", null)).ShouldBeProblemAsync(409, "offer.not_available");
        var better = await OfferIdAsync(a, requestId, 17500);
        // The consumer sees the live offer only, not the one taken back.
        Assert.Equal([better], (await consumer.GetJsonAsync($"/v1/requests/{requestId}")).GetProperty("offers").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()));

        // The consumer says no to one offer.
        var declined = await (await consumer.PostAsync($"/v1/offers/{better}/decline", null)).ReadJsonAsync();
        Assert.Equal(("Matched", "Declined"), (Status(declined), OfferStatuses(declined)[better]));
        await (await consumer.PostAsync($"/v1/offers/{better}/accept", null)).ShouldBeProblemAsync(409, "offer.not_available");

        // An offer whose validity runs out can no longer be accepted.
        var shortLived = await OfferIdAsync(b, requestId, 16000);
        await DbAsync(db => db.Set<Offer>().Where(o => o.Id == shortLived).ExecuteUpdateAsync(set => set.SetProperty(o => o.ValidUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1))));
        await (await consumer.PostAsync($"/v1/offers/{shortLived}/accept", null)).ShouldBeProblemAsync(409, "offer.not_available");
        Assert.Equal("Expired", OfferStatuses(await consumer.GetJsonAsync($"/v1/requests/{requestId}"))[shortLived]);

        // A business that is not interested dismisses the request; it leaves its list.
        var dismissing = invited.Count > 2 ? invited[2] : null;
        if (dismissing is not null)
        {
            Assert.True((await (await dismissing.Owner.PostAsync($"{Organizations}/{dismissing.Id}/opportunities/{requestId}/dismiss", null)).ReadJsonAsync()).GetProperty("dismissed").GetBoolean());
            Assert.Empty((await dismissing.Owner.GetJsonAsync($"{Organizations}/{dismissing.Id}/opportunities")).EnumerateArray());
        }

        // Withdrawing closes what is still open and tells those providers.
        var open = await OfferIdAsync(b, requestId, 15500);
        await api.DispatchOutboxAsync();
        await (await api.NewUser(out _).PostAsync($"/v1/requests/{requestId}/withdraw", null)).ShouldBeProblemAsync(404, "resource.not_found");
        var gone = await (await consumer.PostAsync($"/v1/requests/{requestId}/withdraw", null)).ReadJsonAsync();
        Assert.Equal(("Withdrawn", "Closed"), (Status(gone), OfferStatuses(gone)[open]));
        await (await OfferAsync(a, requestId)).ShouldBeProblemAsync(409, "request.not_open");
        await api.DispatchOutboxAsync();
        Assert.Single(await api.EmailSubjectsAsync(b.OwnerEmail), subject => subject.EndsWith("is closed"));
        Assert.DoesNotContain(await api.EmailSubjectsAsync(a.OwnerEmail), subject => subject.EndsWith("is closed"));
    }

    [Fact]
    public async Task Requests_are_validated_and_limited_per_consumer()
    {
        var categoryId = await NewCategoryAsync();
        var consumer = api.NewUser(out _);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRequestAsync(api.Anonymous(), categoryId)).StatusCode);

        var invalid = await (await consumer.PostJsonAsync("/v1/requests", new
        {
            categoryId = Guid.NewGuid(), description = "short", location = "Nowhereville", preferredDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)),
            budgetMin = 5000, budgetMax = 1000,
        })).ShouldBeProblemAsync(422, "request.invalid");
        foreach (var field in new[] { "categoryId", "description", "location", "preferredDate", "budgetMax" })
            Assert.True(invalid.GetProperty("errors").TryGetProperty(field, out _), field);

        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Created, (await PostRequestAsync(consumer, categoryId, $"Fence job number {i}, fictional.")).StatusCode);
        await (await PostRequestAsync(consumer, categoryId)).ShouldBeProblemAsync(409, "request.too_many_open");
        // Withdrawing one makes room again.
        var firstId = (await consumer.GetJsonAsync("/v1/requests"))[0].GetProperty("id").GetGuid();
        (await consumer.PostAsync($"/v1/requests/{firstId}/withdraw", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await PostRequestAsync(consumer, categoryId)).StatusCode);
    }

    // ---- Outbox -------------------------------------------------------------------------------

    [Fact]
    public async Task An_event_that_keeps_failing_is_retried_then_set_aside_without_blocking_the_others()
    {
        await api.DispatchOutboxAsync();
        var broken = Guid.CreateVersion7();
        await DbAsync(async db =>
        {
            db.Set<OutboxMessage>().Add(new OutboxMessage { Id = broken, Type = "booking.confirmed", PayloadJson = "{ not json", OccurredAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1) });
            return await db.SaveChangesAsync();
        });
        // A healthy event queued after the broken one is still delivered.
        var categoryId = await NewCategoryAsync();
        var provider = await NewProviderAsync(categoryId);
        await PostRequestAsync(api.NewUser(out _), categoryId);

        Assert.True(await api.DispatchOutboxAsync() >= 1);
        Assert.Single(await api.EmailSubjectsAsync(provider.OwnerEmail), subject => subject.StartsWith("New request near you"));
        var state = await DbAsync(db => db.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == broken));
        Assert.Equal((1, true, true, false), (state.Attempts, state.ProcessedAtUtc is null, state.NextAttemptAtUtc > DateTimeOffset.UtcNow, state.DeadLetteredAtUtc is not null));
        Assert.Equal("JsonReaderException", state.LastError);

        // Not due yet: left alone. After the third failure (the test host's limit) it is set aside for good.
        await api.DispatchOutboxAsync();
        Assert.Equal(1, (await DbAsync(db => db.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == broken))).Attempts);
        for (var attempt = 2; attempt <= 3; attempt++)
        {
            await DbAsync(db => db.Set<OutboxMessage>().Where(m => m.Id == broken).ExecuteUpdateAsync(set => set.SetProperty(m => m.NextAttemptAtUtc, (DateTimeOffset?)null)));
            await api.DispatchOutboxAsync();
        }
        state = await DbAsync(db => db.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == broken));
        Assert.Equal((3, true, true), (state.Attempts, state.ProcessedAtUtc is null, state.DeadLetteredAtUtc is not null));
        await DbAsync(db => db.Set<OutboxMessage>().Where(m => m.Id == broken).ExecuteUpdateAsync(set => set.SetProperty(m => m.NextAttemptAtUtc, (DateTimeOffset?)null)));
        await api.DispatchOutboxAsync();
        Assert.Equal(3, (await DbAsync(db => db.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == broken))).Attempts);
    }
}
