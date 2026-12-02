using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.ExternalServices;

public sealed record ProcessorIntent(string IntentId);

public sealed record ProcessorRefund(string RefundId);

/// <summary>
/// The payment processor (Stripe Connect, once agreed). Card details never touch the
/// marketplace: the processor collects them and reports outcomes through signed webhooks.
/// </summary>
public interface IPaymentProcessor
{
    string Name { get; }
    /// <summary>Creates the processor-side payment. The same idempotency key always returns the same intent.</summary>
    Task<ProcessorIntent> CreateIntentAsync(long amount, string currency, string idempotencyKey, CancellationToken cancellationToken);
    Task<ProcessorRefund> RefundAsync(string intentId, long amount, string idempotencyKey, CancellationToken cancellationToken);
    /// <summary>Starts the processor's hosted payout onboarding and reports where the provider stands.</summary>
    Task<(string AccountId, PayoutStatus Status)> OnboardPayoutAccountAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Checks the webhook signature and reads the event; null when the signature does not match.</summary>
    ProcessorEvent? ReadWebhook(string payload, string? signature);
}

/// <summary>
/// Stand-in processor: no money moves and nothing leaves the machine. Ids are derived from
/// the idempotency key, so retries behave like a real processor's. Webhooks are signed with
/// HMAC-SHA256 over the payload, the way real processors do.
/// </summary>
internal sealed class SandboxPaymentProcessor(IOptions<PaymentsOptions> options) : IPaymentProcessor
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Name => PaymentsOptions.SandboxProvider;

    public Task<ProcessorIntent> CreateIntentAsync(long amount, string currency, string idempotencyKey, CancellationToken cancellationToken) =>
        Task.FromResult(new ProcessorIntent($"pi_sbx_{Digest(idempotencyKey)}"));

    public Task<ProcessorRefund> RefundAsync(string intentId, long amount, string idempotencyKey, CancellationToken cancellationToken) =>
        Task.FromResult(new ProcessorRefund($"re_sbx_{Digest(intentId + idempotencyKey)}"));

    public Task<(string AccountId, PayoutStatus Status)> OnboardPayoutAccountAsync(Guid providerId, CancellationToken cancellationToken) =>
        // The sandbox approves at once; a real processor returns Pending until its hosted form is completed.
        Task.FromResult(($"acct_sbx_{providerId:N}", PayoutStatus.Ready));

    public ProcessorEvent? ReadWebhook(string payload, string? signature)
    {
        if (string.IsNullOrEmpty(signature)) return null;
        var expected = Encoding.ASCII.GetBytes(Sign(payload));
        if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signature))) return null;
        try
        {
            var parsed = JsonSerializer.Deserialize<ProcessorEvent>(payload, Json);
            return parsed is { Id.Length: > 0, Type.Length: > 0, IntentId.Length: > 0 } ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What the sandbox "processor" would send for an outcome: the payload and its signature.</summary>
    public (string Payload, string Signature) BuildWebhook(string intentId, string eventType)
    {
        var payload = JsonSerializer.Serialize(new ProcessorEvent($"evt_sbx_{Guid.CreateVersion7():N}", eventType, intentId), Json);
        return (payload, Sign(payload));
    }

    private string Sign(string payload) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Value.WebhookSecret), Encoding.UTF8.GetBytes(payload)));

    private static string Digest(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..24];
}
