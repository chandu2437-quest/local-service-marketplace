using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Marketplace.UnitTests.Payments;

/// <summary>The Stripe adapter against a stand-in for Stripe's API: what it sends, and how it reads answers and webhooks.</summary>
public sealed class StripePaymentProcessorTests
{
    private const string WebhookSecret = "whsec_unit_test_only_0000000000000000000000";
    private const string SecretKey = "sk_test_unit_test_only";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid BookingId = Guid.Parse("0197a000-0000-7000-8000-000000000001");
    private static readonly Guid ProviderId = Guid.Parse("0197a000-0000-7000-8000-000000000002");

    private sealed record Sent(HttpMethod Method, string Path, IReadOnlyDictionary<string, string> Form, string? IdempotencyKey, string? Authorization, string? Version);

    private sealed class FakeStripe : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _answers = new();
        public List<Sent> Requests { get; } = [];
        public Exception? Failure { get; set; }

        public FakeStripe Answer(string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _answers.Enqueue((status, body));
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Failure is not null) throw Failure;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var form = body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=', 2))
                .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]));
            Requests.Add(new Sent(request.Method, request.RequestUri!.AbsolutePath, form,
                request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : null,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("Stripe-Version", out var versions) ? versions.Single() : null));
            var (status, answer) = _answers.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static StripePaymentProcessor Processor(FakeStripe stripe, DateTimeOffset? now = null) => new(
        new HttpClient(stripe) { BaseAddress = new Uri("https://api.stripe.test/") },
        Options.Create(new PaymentsOptions
        {
            Provider = PaymentsOptions.StripeProvider, WebhookSecret = WebhookSecret, StripeSecretKey = SecretKey,
            ReturnBaseUrl = "https://web.example/",
        }),
        new FixedClock(now ?? Now), NullLogger<StripePaymentProcessor>.Instance);

    private static string Sign(string payload, DateTimeOffset at, string secret = WebhookSecret)
    {
        var timestamp = at.ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}")));
        return $"t={timestamp},v1={signature}";
    }

    private static string Event(string type, string objectJson) => "{\"id\":\"evt_1\",\"type\":\"" + type + "\",\"data\":{\"object\":" + objectJson + "}}";

    [Fact]
    public async Task A_charge_becomes_a_hosted_checkout_session_for_the_booking()
    {
        var stripe = new FakeStripe().Answer("""{"id":"cs_test_123","url":"https://checkout.stripe.test/c/pay/cs_test_123"}""");

        var intent = await Processor(stripe).CreateIntentAsync(
            new ProcessorCharge(BookingId, 12_500, "USD", "Home cleaning with Sparkle & Co", "booking:abc"), CancellationToken.None);

        Assert.Equal("cs_test_123", intent.IntentId);
        var sent = Assert.Single(stripe.Requests);
        Assert.Equal((HttpMethod.Post, "/v1/checkout/sessions"), (sent.Method, sent.Path));
        Assert.Equal("booking:abc", sent.IdempotencyKey);
        Assert.Equal($"Bearer {SecretKey}", sent.Authorization);
        Assert.Equal(StripePaymentProcessor.ApiVersion, sent.Version);
        Assert.Equal("payment", sent.Form["mode"]);
        Assert.Equal("usd", sent.Form["line_items[0][price_data][currency]"]);
        Assert.Equal("12500", sent.Form["line_items[0][price_data][unit_amount]"]);
        Assert.Equal("Home cleaning with Sparkle & Co", sent.Form["line_items[0][price_data][product_data][name]"]);
        Assert.Equal(BookingId.ToString(), sent.Form["client_reference_id"]);
        // The money stays on the platform, tagged with the booking, until it is transferred after the job.
        Assert.Equal(BookingId.ToString(), sent.Form["payment_intent_data[transfer_group]"]);
        Assert.DoesNotContain(sent.Form.Keys, key => key.Contains("transfer_data") || key.Contains("application_fee"));
        Assert.Equal(Now.AddMinutes(31).ToUnixTimeSeconds().ToString(), sent.Form["expires_at"]);
        Assert.Equal($"https://web.example/bookings/{BookingId}?notice=returned", sent.Form["success_url"]);
        Assert.Equal($"https://web.example/checkout/pay/{BookingId}", sent.Form["cancel_url"]);
    }

    [Theory]
    [InlineData("open", true)]
    [InlineData("complete", false)]
    [InlineData("expired", false)]
    public async Task The_payment_page_is_offered_only_while_the_session_is_open(string status, bool offered)
    {
        var stripe = new FakeStripe().Answer($$"""{"id":"cs_test_123","status":"{{status}}","url":"https://checkout.stripe.test/c/pay/cs_test_123"}""");

        var page = await Processor(stripe).GetPaymentPageAsync("cs_test_123", CancellationToken.None);

        Assert.Equal(offered ? "https://checkout.stripe.test/c/pay/cs_test_123" : null, page?.ToString());
        Assert.Equal((HttpMethod.Get, "/v1/checkout/sessions/cs_test_123"), (stripe.Requests[0].Method, stripe.Requests[0].Path));
    }

    [Fact]
    public async Task A_refund_goes_against_the_sessions_payment()
    {
        var stripe = new FakeStripe()
            .Answer("""{"id":"cs_test_123","status":"complete","payment_intent":"pi_777"}""")
            .Answer("""{"id":"re_555"}""");

        var refund = await Processor(stripe).RefundAsync("cs_test_123", 4_000, "cancel:abc", CancellationToken.None);

        Assert.Equal("re_555", refund.RefundId);
        var sent = stripe.Requests[1];
        Assert.Equal((HttpMethod.Post, "/v1/refunds"), (sent.Method, sent.Path));
        Assert.Equal("cancel:abc", sent.IdempotencyKey);
        Assert.Equal("pi_777", sent.Form["payment_intent"]);
        Assert.Equal("4000", sent.Form["amount"]);
    }

    [Fact]
    public async Task First_onboarding_opens_an_express_account_and_returns_the_hosted_form()
    {
        var stripe = new FakeStripe()
            .Answer("""{"id":"acct_1"}""")
            .Answer("""{"url":"https://connect.stripe.test/setup/e/acct_1/x"}""");

        var account = await Processor(stripe).OnboardPayoutAccountAsync(ProviderId, null, CancellationToken.None);

        Assert.Equal(("acct_1", PayoutStatus.Pending, "https://connect.stripe.test/setup/e/acct_1/x"),
            (account.AccountId, account.Status, account.OnboardingUrl?.ToString()));
        var created = stripe.Requests[0];
        Assert.Equal("/v1/accounts", created.Path);
        Assert.Equal($"payout-account:{ProviderId:N}", created.IdempotencyKey);
        Assert.Equal("express", created.Form["type"]);
        Assert.Equal("true", created.Form["capabilities[transfers][requested]"]);
        var link = stripe.Requests[1];
        Assert.Equal("/v1/account_links", link.Path);
        Assert.Equal("acct_1", link.Form["account"]);
        Assert.Equal("account_onboarding", link.Form["type"]);
        Assert.Equal($"https://web.example/business/{ProviderId}/calendar", link.Form["return_url"]);
    }

    [Fact]
    public async Task Repeated_onboarding_reuses_the_account_and_stops_once_stripe_can_pay_it()
    {
        var unfinished = new FakeStripe()
            .Answer("""{"id":"acct_1","details_submitted":false,"payouts_enabled":false,"capabilities":{"transfers":"inactive"}}""")
            .Answer("""{"url":"https://connect.stripe.test/setup/e/acct_1/y"}""");
        var again = await Processor(unfinished).OnboardPayoutAccountAsync(ProviderId, "acct_1", CancellationToken.None);
        Assert.Equal(("acct_1", PayoutStatus.Pending), (again.AccountId, again.Status));
        Assert.NotNull(again.OnboardingUrl);
        Assert.DoesNotContain(unfinished.Requests, request => request.Path == "/v1/accounts");

        var finished = new FakeStripe()
            .Answer("""{"id":"acct_1","details_submitted":true,"payouts_enabled":true,"capabilities":{"transfers":"active"}}""");
        var done = await Processor(finished).OnboardPayoutAccountAsync(ProviderId, "acct_1", CancellationToken.None);
        Assert.Equal((PayoutStatus.Ready, null), (done.Status, done.OnboardingUrl));
        Assert.Single(finished.Requests);
    }

    [Theory]
    [InlineData(true, true, "active", PayoutStatus.Ready)]
    [InlineData(true, false, "active", PayoutStatus.Pending)]
    [InlineData(false, true, "active", PayoutStatus.Pending)]
    [InlineData(true, true, "pending", PayoutStatus.Pending)]
    public async Task An_account_is_ready_only_when_stripe_can_transfer_and_pay_out(bool submitted, bool payouts, string transfers, PayoutStatus expected)
    {
        var account = JsonSerializer.Serialize(new { id = "acct_1", details_submitted = submitted, payouts_enabled = payouts, capabilities = new { transfers } });
        var stripe = new FakeStripe().Answer(account);
        Assert.Equal(expected, await Processor(stripe).GetPayoutStatusAsync("acct_1", CancellationToken.None));
    }

    [Fact]
    public async Task A_refusal_or_an_outage_is_reported_as_the_payment_service_being_unavailable()
    {
        var refused = new FakeStripe().Answer("""{"error":{"type":"invalid_request_error","code":"parameter_missing","message":"secret detail"}}""", HttpStatusCode.BadRequest);
        var error = await Assert.ThrowsAsync<MarketplaceException>(() => Processor(refused).GetPaymentPageAsync("cs_test_123", CancellationToken.None));
        Assert.Equal((502, PaymentErrorCodes.ProcessorUnavailable), (error.Status, error.Code));
        Assert.DoesNotContain("secret detail", error.Message);

        var down = new FakeStripe { Failure = new HttpRequestException("no route") };
        error = await Assert.ThrowsAsync<MarketplaceException>(() => Processor(down).GetPayoutStatusAsync("acct_1", CancellationToken.None));
        Assert.Equal(502, error.Status);

        var timedOut = new FakeStripe { Failure = new TaskCanceledException("timeout") };
        error = await Assert.ThrowsAsync<MarketplaceException>(() => Processor(timedOut).GetPayoutStatusAsync("acct_1", CancellationToken.None));
        Assert.Equal(502, error.Status);
    }

    [Theory]
    [InlineData("checkout.session.completed", """{"id":"cs_test_123","payment_status":"paid"}""", ProcessorEventTypes.PaymentSucceeded, "cs_test_123")]
    [InlineData("checkout.session.async_payment_succeeded", """{"id":"cs_test_123","payment_status":"paid"}""", ProcessorEventTypes.PaymentSucceeded, "cs_test_123")]
    [InlineData("checkout.session.async_payment_failed", """{"id":"cs_test_123","payment_status":"unpaid"}""", ProcessorEventTypes.PaymentFailed, "cs_test_123")]
    [InlineData("checkout.session.expired", """{"id":"cs_test_123","payment_status":"unpaid"}""", ProcessorEventTypes.PaymentFailed, "cs_test_123")]
    // Submitted with a delayed method: not paid yet, so nothing may be confirmed.
    [InlineData("checkout.session.completed", """{"id":"cs_test_123","payment_status":"unpaid"}""", "checkout.session.completed", "")]
    // A card decline leaves the session open for another try.
    [InlineData("payment_intent.payment_failed", """{"id":"pi_777"}""", "payment_intent.payment_failed", "")]
    [InlineData("charge.refunded", """{"id":"ch_1"}""", "charge.refunded", "")]
    public void Signed_events_are_mapped_to_what_the_marketplace_acts_on(string type, string subject, string expectedType, string expectedIntent)
    {
        var payload = Event(type, subject);

        var read = Processor(new FakeStripe()).ReadWebhook(payload, Sign(payload, Now));

        Assert.Equal(new ProcessorEvent("evt_1", expectedType, expectedIntent), read);
    }

    [Fact]
    public void Events_with_a_wrong_missing_or_stale_signature_are_refused()
    {
        var payload = Event("checkout.session.completed", """{"id":"cs_test_123","payment_status":"paid"}""");
        var processor = Processor(new FakeStripe());

        Assert.NotNull(processor.ReadWebhook(payload, Sign(payload, Now.AddMinutes(-4))));
        Assert.Null(processor.ReadWebhook(payload, null));
        Assert.Null(processor.ReadWebhook(payload, "nonsense"));
        Assert.Null(processor.ReadWebhook(payload, Sign(payload, Now, secret: "whsec_someone_elses_secret_000000000000000")));
        Assert.Null(processor.ReadWebhook(payload + " ", Sign(payload, Now)));
        // A genuine delivery replayed later.
        Assert.Null(processor.ReadWebhook(payload, Sign(payload, Now.AddMinutes(-6))));
        Assert.Null(processor.ReadWebhook(payload, Sign(payload, Now).Replace("v1=", "v0=")));
        Assert.Null(processor.ReadWebhook("not json", Sign("not json", Now)));
    }

    [Fact]
    public void Either_signature_is_accepted_while_stripe_rotates_the_secret()
    {
        var payload = Event("checkout.session.expired", """{"id":"cs_test_123"}""");
        var good = Sign(payload, Now);
        var header = $"{good.Split(',')[0]},v1={new string('0', 64)},{good.Split(',')[1]}";

        Assert.NotNull(Processor(new FakeStripe()).ReadWebhook(payload, header));
    }

    [Fact]
    public async Task What_stripe_itself_recorded_is_read_in_one_call_for_reconciliation()
    {
        var stripe = new FakeStripe()
            .Answer("""{"id":"cs_test_123","payment_status":"paid","amount_total":10000,"payment_intent":{"id":"pi_1","latest_charge":{"id":"ch_1","amount_refunded":2500,"disputed":true}}}""")
            .Answer("""{"id":"cs_test_456","payment_status":"unpaid","amount_total":10000,"payment_intent":null}""");
        var processor = Processor(stripe);

        Assert.Equal(new ProcessorChargeState(true, 10000, 2500, true), await processor.GetChargeStateAsync("cs_test_123", CancellationToken.None));
        // Unpaid: nothing was taken, whatever the session would have cost.
        Assert.Equal(new ProcessorChargeState(false, 0, 0, false), await processor.GetChargeStateAsync("cs_test_456", CancellationToken.None));
        Assert.All(stripe.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
        Assert.Equal("/v1/checkout/sessions/cs_test_123", stripe.Requests[0].Path);
    }
}
