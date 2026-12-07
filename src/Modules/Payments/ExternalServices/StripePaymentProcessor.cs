using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.ExternalServices;

/// <summary>
/// Stripe (ADR 0010). Consumers pay on Stripe's hosted Checkout page, so no card details
/// reach the marketplace; the "intent" the marketplace keeps is the Checkout Session id.
/// The money is charged on the platform account and tagged with the booking
/// (<c>transfer_group</c>), ready to be transferred to the provider's connected account
/// after the job. Providers are onboarded as Stripe Connect Express accounts.
/// </summary>
internal sealed class StripePaymentProcessor(
    HttpClient http, IOptions<PaymentsOptions> options, TimeProvider clock, ILogger<StripePaymentProcessor> logger) : IPaymentProcessor
{
    public const string ApiVersion = "2024-06-20";
    /// <summary>Stripe's shortest allowed session lifetime is 30 minutes; the margin absorbs clock differences.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(31);
    /// <summary>How old a webhook's timestamp may be, so a captured delivery cannot be replayed later.</summary>
    public static readonly TimeSpan SignatureTolerance = TimeSpan.FromMinutes(5);

    public string Name => PaymentsOptions.StripeProvider;

    public string SignatureHeader => "Stripe-Signature";

    public async Task<ProcessorIntent> CreateIntentAsync(ProcessorCharge charge, CancellationToken cancellationToken)
    {
        var booking = charge.BookingId.ToString();
        using var session = await SendAsync(HttpMethod.Post, "v1/checkout/sessions", charge.IdempotencyKey, cancellationToken,
            ("mode", "payment"),
            ("client_reference_id", booking),
            ("metadata[booking_id]", booking),
            ("line_items[0][quantity]", "1"),
            ("line_items[0][price_data][currency]", charge.Currency.ToLowerInvariant()),
            ("line_items[0][price_data][unit_amount]", charge.Amount.ToString(CultureInfo.InvariantCulture)),
            ("line_items[0][price_data][product_data][name]", charge.Description),
            ("payment_intent_data[transfer_group]", booking),
            ("payment_intent_data[metadata][booking_id]", booking),
            ("expires_at", clock.GetUtcNow().Add(SessionLifetime).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            // The browser coming back proves nothing: the booking is confirmed by the webhook alone.
            ("success_url", Return($"bookings/{booking}?notice=returned")),
            ("cancel_url", Return($"checkout/pay/{booking}")));
        return new ProcessorIntent(Text(session, "id") ?? throw Unavailable());
    }

    public async Task<Uri?> GetPaymentPageAsync(string intentId, CancellationToken cancellationToken)
    {
        using var session = await SendAsync(HttpMethod.Get, $"v1/checkout/sessions/{Uri.EscapeDataString(intentId)}", null, cancellationToken);
        return Text(session, "status") == "open" && Uri.TryCreate(Text(session, "url"), UriKind.Absolute, out var url) ? url : null;
    }

    public async Task<ProcessorRefund> RefundAsync(string intentId, long amount, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var session = await SendAsync(HttpMethod.Get, $"v1/checkout/sessions/{Uri.EscapeDataString(intentId)}", null, cancellationToken);
        var paymentIntent = Text(session, "payment_intent") ?? throw Unavailable();
        using var refund = await SendAsync(HttpMethod.Post, "v1/refunds", idempotencyKey, cancellationToken,
            ("payment_intent", paymentIntent),
            ("amount", amount.ToString(CultureInfo.InvariantCulture)));
        return new ProcessorRefund(Text(refund, "id") ?? throw Unavailable());
    }

    public async Task<ProcessorChargeState?> GetChargeStateAsync(string intentId, CancellationToken cancellationToken)
    {
        // One call: the session, with its payment intent and that intent's charge filled in.
        using var session = await SendAsync(HttpMethod.Get,
            $"v1/checkout/sessions/{Uri.EscapeDataString(intentId)}?expand[]=payment_intent.latest_charge", null, cancellationToken);
        var root = session.RootElement;
        var paid = Text(root, "payment_status") == "paid";
        var charge = root.TryGetProperty("payment_intent", out var intent) && intent.ValueKind == JsonValueKind.Object
                     && intent.TryGetProperty("latest_charge", out var found) && found.ValueKind == JsonValueKind.Object ? found : default;
        return new ProcessorChargeState(paid, paid ? Number(root, "amount_total") : 0,
            charge.ValueKind == JsonValueKind.Object ? Number(charge, "amount_refunded") : 0,
            charge.ValueKind == JsonValueKind.Object && Flag(charge, "disputed"));
    }

    public async Task<ProcessorPayoutAccount> OnboardPayoutAccountAsync(Guid providerId, string? existingAccountId, CancellationToken cancellationToken)
    {
        var accountId = existingAccountId;
        var status = PayoutStatus.Pending;
        if (string.IsNullOrEmpty(accountId))
        {
            // The key makes a repeated first attempt return the same account instead of a second one.
            using var account = await SendAsync(HttpMethod.Post, "v1/accounts", $"payout-account:{providerId:N}", cancellationToken,
                ("type", "express"),
                ("capabilities[transfers][requested]", "true"),
                ("metadata[provider_id]", providerId.ToString()));
            accountId = Text(account, "id") ?? throw Unavailable();
        }
        else
        {
            status = await GetPayoutStatusAsync(accountId, cancellationToken);
        }

        if (status == PayoutStatus.Ready) return new ProcessorPayoutAccount(accountId, status, null);

        var calendar = Return($"business/{providerId}/calendar");
        using var link = await SendAsync(HttpMethod.Post, "v1/account_links", null, cancellationToken,
            ("account", accountId),
            ("type", "account_onboarding"),
            ("refresh_url", calendar),
            ("return_url", calendar));
        return new ProcessorPayoutAccount(accountId, status,
            Uri.TryCreate(Text(link, "url"), UriKind.Absolute, out var url) ? url : throw Unavailable());
    }

    public async Task<PayoutStatus> GetPayoutStatusAsync(string accountId, CancellationToken cancellationToken)
    {
        using var account = await SendAsync(HttpMethod.Get, $"v1/accounts/{Uri.EscapeDataString(accountId)}", null, cancellationToken);
        var root = account.RootElement;
        var transfers = root.TryGetProperty("capabilities", out var capabilities) ? Text(capabilities, "transfers") : null;
        return Flag(root, "details_submitted") && Flag(root, "payouts_enabled") && transfers == "active"
            ? PayoutStatus.Ready
            : PayoutStatus.Pending;
    }

    public ProcessorEvent? ReadWebhook(string payload, string? signature)
    {
        if (!SignatureMatches(payload, signature)) return null;
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (Text(root, "id") is not { Length: > 0 } id || Text(root, "type") is not { Length: > 0 } type) return null;
            var subject = root.TryGetProperty("data", out var data) && data.TryGetProperty("object", out var found) ? found : default;
            var sessionId = subject.ValueKind == JsonValueKind.Object ? Text(subject, "id") ?? "" : "";

            return type switch
            {
                // "completed" only says the form was submitted; delayed methods are still unpaid at that point.
                "checkout.session.completed" when Text(subject, "payment_status") is "paid" or "no_payment_required" =>
                    new ProcessorEvent(id, ProcessorEventTypes.PaymentSucceeded, sessionId),
                "checkout.session.async_payment_succeeded" => new ProcessorEvent(id, ProcessorEventTypes.PaymentSucceeded, sessionId),
                "checkout.session.async_payment_failed" or "checkout.session.expired" =>
                    new ProcessorEvent(id, ProcessorEventTypes.PaymentFailed, sessionId),
                // Genuine but of no use here: acknowledged so Stripe stops retrying, matched to no payment.
                _ => new ProcessorEvent(id, type, ""),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Stripe signs "{timestamp}.{payload}" with the endpoint's secret: <c>t=...,v1=...</c>.</summary>
    private bool SignatureMatches(string payload, string? header)
    {
        if (string.IsNullOrEmpty(header)) return false;
        string? timestamp = null;
        var candidates = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, value) = (part[..separator], part[(separator + 1)..]);
            if (key == "t") timestamp = value;
            else if (key == "v1") candidates.Add(value);
        }

        if (timestamp is null || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)) return false;
        if ((clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > SignatureTolerance) return false;

        var expected = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.Value.WebhookSecret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"))));
        // During a secret rotation Stripe sends one signature per active secret.
        var matched = false;
        foreach (var candidate in candidates)
            matched |= CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(candidate));
        return matched;
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, string? idempotencyKey, CancellationToken cancellationToken,
        params (string Key, string Value)[] form)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.StripeSecretKey);
        request.Headers.Add("Stripe-Version", ApiVersion);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        if (method == HttpMethod.Post) request.Content = new FormUrlEncodedContent(form.Select(f => KeyValuePair.Create(f.Key, f.Value)));

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            if (response.IsSuccessStatusCode) return document;

            using (document)
            {
                var error = document.RootElement.TryGetProperty("error", out var found) ? found : default;
                // Only Stripe's own codes are logged: its messages can repeat what was sent.
                logger.LogError("Stripe refused {Method} {Path}: {Status} {Type} {Code} (request {RequestId})",
                    method.Method, path.Split('/')[1], (int)response.StatusCode,
                    error.ValueKind == JsonValueKind.Object ? Text(error, "type") : null,
                    error.ValueKind == JsonValueKind.Object ? Text(error, "code") : null,
                    response.Headers.TryGetValues("Request-Id", out var ids) ? ids.FirstOrDefault() : null);
            }
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException
            || (failure is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Stripe could not be reached for {Method} {Path}: {Failure}", method.Method, path.Split('/')[1], failure.GetType().Name);
        }
        throw Unavailable();
    }

    private string Return(string path) => $"{options.Value.ReturnBaseUrl!.TrimEnd('/')}/{path}";

    private static MarketplaceException Unavailable() =>
        new(502, PaymentErrorCodes.ProcessorUnavailable, "The payment service is not available right now. Try again in a moment.");

    private static string? Text(JsonDocument document, string name) => Text(document.RootElement, name);

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
