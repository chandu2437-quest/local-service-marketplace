using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.DataAccess;
using Marketplace.Modules.Requests.DataObjects;
using Marketplace.Modules.Requests.Managers;
using Marketplace.SharedKernel.Errors;

namespace Marketplace.UnitTests.Requests;

public sealed class RequestRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    [Fact]
    public void Verified_providers_are_invited_first_then_the_nearest_and_nobody_twice()
    {
        MatchCandidate[] candidates =
        [
            new(Id(1), IsVerified: false, DistanceMeters: 100), new(Id(2), true, 9000), new(Id(3), true, 2000),
            new(Id(4), false, 50), new(Id(5), true, 500),
        ];

        Assert.Equal([Id(5), Id(3), Id(2)], RequestRules.Pick(candidates, new HashSet<Guid>(), 3));
        // The next round leaves out those already asked.
        Assert.Equal([Id(4), Id(1)], RequestRules.Pick(candidates, new HashSet<Guid> { Id(5), Id(3), Id(2) }, 3));
        Assert.Empty(RequestRules.Pick(candidates, new HashSet<Guid>(), 0));
        Assert.Equal([Id(5)], RequestRules.Pick([.. candidates, new(Id(5), true, 500)], new HashSet<Guid>(), 1));
    }

    [Fact]
    public void A_request_needs_a_category_a_description_a_place_and_sensible_dates_and_amounts()
    {
        var errors = new ValidationErrors();
        RequestRules.Validate(new NewRequest(Guid.NewGuid(), "Fix three fence panels.", "75038", Today, 0, 0), Today, errors);
        RequestRules.Validate(new NewRequest(Guid.NewGuid(), "Fix three fence panels.", "Irving", null, null, null), Today, errors);
        Assert.False(errors.Any);

        var thrown = Assert.Throws<MarketplaceException>(() =>
        {
            var bad = new ValidationErrors();
            RequestRules.Validate(new NewRequest(null, " too short ", " ", Today.AddDays(-1), -1, 5), Today, bad);
            RequestRules.Validate(new NewRequest(Guid.NewGuid(), new string('x', 2001), "75038", Today.AddDays(181), 500, 100), Today, bad);
            bad.ThrowIfAny();
        });
        Assert.Equal(["budgetMax", "budgetMin", "categoryId", "description", "location", "preferredDate"], thrown.FieldErrors!.Keys.Order());
        Assert.Equal(2, thrown.FieldErrors!["description"].Length);
    }

    [Fact]
    public void An_offer_must_say_what_it_covers_and_stay_valid_long_enough_but_not_forever()
    {
        NewOffer Offer(DateTimeOffset? validUntil, int? duration = 60) => new(Guid.NewGuid(), 10000, duration, "Everything needed.", null, validUntil);
        string[] Fields(NewOffer offer)
        {
            var errors = new ValidationErrors();
            RequestRules.Validate(offer, Now, maxValidDays: 14, errors);
            try
            {
                errors.ThrowIfAny();
                return [];
            }
            catch (MarketplaceException e)
            {
                return [.. e.FieldErrors!.Keys.Order()];
            }
        }

        Assert.Empty(Fields(Offer(Now.AddHours(1))));
        Assert.Empty(Fields(Offer(Now.AddDays(14), duration: null)));
        Assert.Equal(["validUntilUtc"], Fields(Offer(Now.AddMinutes(59))));
        Assert.Equal(["validUntilUtc"], Fields(Offer(Now.AddDays(14).AddMinutes(1))));
        Assert.Equal(["validUntilUtc"], Fields(Offer(null)));
        Assert.Equal(["durationMinutes"], Fields(Offer(Now.AddDays(1), duration: 10)));
        Assert.Equal(["amount", "included", "serviceId"], Fields(new NewOffer(null, null, null, " ", null, Now.AddDays(1))));
    }

    // ---- Settling against the clock -----------------------------------------------------------

    private static RequestAggregate Aggregate(RequestStatus status, DateTimeOffset expires, int matches, params Offer[] offers)
    {
        var request = new ServiceRequest { Id = Id(100), Status = status, ExpiresAtUtc = expires, UpdatedAtUtc = Now.AddDays(-1) };
        request.AcceptedOfferId = offers.FirstOrDefault(o => o.Status == OfferStatus.Accepted)?.Id;
        return new RequestAggregate(request, [.. offers],
            [.. Enumerable.Range(1, matches).Select(n => new RequestMatch { RequestId = request.Id, ProviderId = Id(n) })]);
    }

    private static Offer Offer(int n, OfferStatus status, DateTimeOffset validUntil) =>
        new() { Id = Id(200 + n), RequestId = Id(100), ProviderId = Id(n), Status = status, ValidUntilUtc = validUntil };

    [Theory]
    [InlineData(0, 0, RequestStatus.Open)]
    [InlineData(3, 0, RequestStatus.Matched)]
    [InlineData(3, 1, RequestStatus.OffersReceived)]
    public void A_request_collecting_offers_reads_as_its_furthest_stage(int matches, int liveOffers, RequestStatus expected)
    {
        var aggregate = Aggregate(RequestStatus.Open, Now.AddDays(3), matches,
            [.. Enumerable.Range(1, liveOffers).Select(n => Offer(n, OfferStatus.Sent, Now.AddDays(1)))]);

        Assert.Equal(expected != RequestStatus.Open, RequestLifecycle.Settle(aggregate, Now));
        Assert.Equal(expected, aggregate.Request.Status);
        // Settling again changes nothing.
        Assert.False(RequestLifecycle.Settle(aggregate, Now));
    }

    [Fact]
    public void Offers_expire_on_their_own_date_and_the_request_falls_back_to_waiting()
    {
        var aggregate = Aggregate(RequestStatus.OffersReceived, Now.AddDays(3), 2, Offer(1, OfferStatus.Sent, Now.AddMinutes(-1)), Offer(2, OfferStatus.Declined, Now.AddDays(1)));

        Assert.True(RequestLifecycle.Settle(aggregate, Now));

        Assert.Equal((RequestStatus.Matched, OfferStatus.Expired, OfferStatus.Declined), (aggregate.Request.Status, aggregate.Offers[0].Status, aggregate.Offers[1].Status));
    }

    [Fact]
    public void Past_its_deadline_a_request_expires_and_closes_the_offers_still_waiting()
    {
        var aggregate = Aggregate(RequestStatus.OffersReceived, Now.AddSeconds(-1), 2, Offer(1, OfferStatus.Sent, Now.AddDays(1)), Offer(2, OfferStatus.Withdrawn, Now.AddDays(1)));

        Assert.True(RequestLifecycle.Settle(aggregate, Now));

        Assert.Equal((RequestStatus.Expired, OfferStatus.Closed, OfferStatus.Withdrawn), (aggregate.Request.Status, aggregate.Offers[0].Status, aggregate.Offers[1].Status));
    }

    [Fact]
    public void An_accepted_offer_stands_past_the_request_deadline_until_its_own_validity_ends()
    {
        var aggregate = Aggregate(RequestStatus.Accepted, Now.AddDays(-1), 2, Offer(1, OfferStatus.Accepted, Now.AddHours(2)), Offer(2, OfferStatus.Sent, Now.AddDays(1)));
        Assert.False(RequestLifecycle.Settle(aggregate, Now));
        Assert.Equal(RequestStatus.Accepted, aggregate.Request.Status);

        // When it runs out unbooked, the request is released; here its own deadline has passed too.
        Assert.True(RequestLifecycle.Settle(aggregate, Now.AddHours(3)));
        Assert.Equal((RequestStatus.Expired, null, OfferStatus.Expired, OfferStatus.Closed),
            (aggregate.Request.Status, aggregate.Request.AcceptedOfferId, aggregate.Offers[0].Status, aggregate.Offers[1].Status));
    }

    [Fact]
    public void When_the_accepted_offer_runs_out_in_time_the_other_offers_can_be_accepted_again()
    {
        var aggregate = Aggregate(RequestStatus.Accepted, Now.AddDays(3), 2, Offer(1, OfferStatus.Accepted, Now.AddMinutes(-5)), Offer(2, OfferStatus.Sent, Now.AddDays(1)));

        Assert.True(RequestLifecycle.Settle(aggregate, Now));

        Assert.Equal((RequestStatus.OffersReceived, null, OfferStatus.Expired, OfferStatus.Sent),
            (aggregate.Request.Status, aggregate.Request.AcceptedOfferId, aggregate.Offers[0].Status, aggregate.Offers[1].Status));
    }

    [Theory]
    [InlineData(RequestStatus.Booked)]
    [InlineData(RequestStatus.Withdrawn)]
    [InlineData(RequestStatus.Expired)]
    public void A_finished_request_never_changes_again(RequestStatus status)
    {
        var aggregate = Aggregate(status, Now.AddDays(-10), 2, Offer(1, OfferStatus.Closed, Now.AddDays(-9)));
        Assert.False(RequestLifecycle.Settle(aggregate, Now));
        Assert.Equal(status, aggregate.Request.Status);
    }
}
