using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Marketplace.IntegrationTests.Support;

/// <summary>
/// Stands in for Stripe's API so the Stripe adapter can be driven through the real host.
/// Nothing leaves the machine. It answers the few calls the adapter makes and remembers them.
/// </summary>
public sealed class FakeStripe : HttpMessageHandler
{
    public const string WebhookSecret = "whsec_integration_tests_only_000000000000000";
    public const string SecretKey = "sk_test_integration_tests_only";
    public const string ReturnBaseUrl = "https://web.test";

    public sealed record Call(HttpMethod Method, string Path, IReadOnlyDictionary<string, string> Form, string? IdempotencyKey);

    public ConcurrentQueue<Call> Calls { get; } = new();
    /// <summary>Whether connected accounts have finished Stripe's onboarding form.</summary>
    public bool AccountsReady { get; set; }
    public bool Down { get; set; }

    // What "Stripe" knows about each Checkout Session, for reconciliation.
    private readonly ConcurrentDictionary<string, long> _amounts = new();
    private readonly ConcurrentDictionary<string, bool> _paid = new();
    private readonly ConcurrentDictionary<string, long> _refunded = new();
    private readonly ConcurrentDictionary<string, bool> _disputed = new();

    /// <summary>The customer paid on Stripe's page. Sending the webhook about it is up to the test.</summary>
    public void Pay(string sessionId) => _paid[sessionId] = true;

    /// <summary>Someone returned money on Stripe's dashboard, behind the marketplace's back.</summary>
    public void RefundOnDashboard(string sessionId, long amount) => _refunded.AddOrUpdate(Intent(sessionId), amount, (_, before) => before + amount);

    public void Dispute(string sessionId) => _disputed[sessionId] = true;

    private static string Intent(string sessionId) => $"pi_test_{sessionId[8..]}";

    public IEnumerable<Call> CallsTo(string path) => Calls.Where(call => call.Path == path);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var form = body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]));
        var path = request.RequestUri!.AbsolutePath;
        Calls.Enqueue(new Call(request.Method, path, form, request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : null));
        if (Down) return Json(HttpStatusCode.ServiceUnavailable, new { error = new { type = "api_error" } });
        if (request.Headers.Authorization?.Parameter != SecretKey) return Json(HttpStatusCode.Unauthorized, new { error = new { type = "invalid_request_error" } });

        var id = path.Split('/')[^1];
        return (request.Method.Method, path) switch
        {
            ("POST", "/v1/accounts") => Json(HttpStatusCode.OK, new { id = $"acct_test_{form["metadata[provider_id]"].Replace("-", "")}" }),
            ("POST", "/v1/account_links") => Json(HttpStatusCode.OK, new { url = $"https://connect.stripe.test/setup/{form["account"]}" }),
            ("GET", _) when path.StartsWith("/v1/accounts/") => Json(HttpStatusCode.OK, new
            {
                id, details_submitted = AccountsReady, payouts_enabled = AccountsReady,
                capabilities = new { transfers = AccountsReady ? "active" : "inactive" },
            }),
            ("POST", "/v1/checkout/sessions") => Json(HttpStatusCode.OK, Created(SessionId(form["client_reference_id"]), long.Parse(form["line_items[0][price_data][unit_amount]"]))),
            ("GET", _) when path.StartsWith("/v1/checkout/sessions/") => Json(HttpStatusCode.OK, Session(id, expanded: request.RequestUri.Query.Contains("expand"))),
            ("POST", "/v1/refunds") => Json(HttpStatusCode.OK, Refund(form["payment_intent"], long.Parse(form["amount"]))),
            _ => Json(HttpStatusCode.NotFound, new { error = new { type = "invalid_request_error", code = "resource_missing" } }),
        };
    }

    public static string SessionId(string bookingId) => $"cs_test_{bookingId.Replace("-", "")}";

    private object Created(string id, long amount)
    {
        _amounts[id] = amount;
        return Session(id, expanded: false);
    }

    private object Refund(string intent, long amount)
    {
        _refunded.AddOrUpdate(intent, amount, (_, before) => before + amount);
        return new { id = $"re_test_{Guid.NewGuid():N}" };
    }

    private object Session(string id, bool expanded)
    {
        var paid = _paid.ContainsKey(id);
        object? charge = paid ? new { id = $"ch_test_{id[8..]}", amount_refunded = _refunded.GetValueOrDefault(Intent(id)), disputed = _disputed.ContainsKey(id) } : null;
        return new
        {
            id, status = "open", url = $"https://checkout.stripe.test/c/pay/{id}",
            payment_status = paid ? "paid" : "unpaid", amount_total = _amounts.GetValueOrDefault(id),
            payment_intent = expanded ? new { id = Intent(id), latest_charge = charge } : (object)Intent(id),
        };
    }

    /// <summary>A webhook as Stripe would send it: the payload and its <c>Stripe-Signature</c> header.</summary>
    public static (string Payload, string Signature) Webhook(string type, object subject, string? secret = null)
    {
        var payload = JsonSerializer.Serialize(new { id = $"evt_test_{Guid.NewGuid():N}", type, data = new { @object = subject } });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret ?? WebhookSecret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}")));
        return (payload, $"t={timestamp},v1={signature}");
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}
