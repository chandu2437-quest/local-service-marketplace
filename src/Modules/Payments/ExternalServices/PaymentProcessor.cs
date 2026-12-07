using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.ExternalServices;

/// <summary>What the processor is asked to collect for one booking. Amounts are integer minor units.</summary>
public sealed record ProcessorCharge(Guid BookingId, long Amount, string Currency, string Description, string IdempotencyKey);

public sealed record ProcessorIntent(string IntentId);

public sealed record ProcessorRefund(string RefundId);

/// <param name="OnboardingUrl">The processor's hosted form the provider still has to complete; null when there is none.</param>
public sealed record ProcessorPayoutAccount(string AccountId, PayoutStatus Status, Uri? OnboardingUrl);

/// <summary>
/// The payment processor. Card details never touch the marketplace: the processor collects
/// them on its own page and reports outcomes through signed webhooks.
/// </summary>
public interface IPaymentProcessor
{
    string Name { get; }
    /// <summary>The request header that carries the webhook signature.</summary>
    string SignatureHeader { get; }
    /// <summary>Creates the processor-side payment. The same idempotency key always returns the same intent.</summary>
    Task<ProcessorIntent> CreateIntentAsync(ProcessorCharge charge, CancellationToken cancellationToken);
    /// <summary>Where the consumer pays; null when the processor has no page of its own (the sandbox) or the page has closed.</summary>
    Task<Uri?> GetPaymentPageAsync(string intentId, CancellationToken cancellationToken);
    Task<ProcessorRefund> RefundAsync(string intentId, long amount, string idempotencyKey, CancellationToken cancellationToken);
    /// <summary>What the processor itself says about a payment, for reconciliation; null when it keeps no record (the sandbox).</summary>
    Task<ProcessorChargeState?> GetChargeStateAsync(string intentId, CancellationToken cancellationToken);
    /// <summary>Starts or resumes the processor's hosted payout onboarding and reports where the provider stands.</summary>
    Task<ProcessorPayoutAccount> OnboardPayoutAccountAsync(Guid providerId, string? existingAccountId, CancellationToken cancellationToken);
    /// <summary>Asks the processor whether it can pay this account now.</summary>
    Task<PayoutStatus> GetPayoutStatusAsync(string accountId, CancellationToken cancellationToken);
    /// <summary>
    /// Checks the webhook signature and reads the event; null when the signature does not match.
    /// An event the marketplace has no use for comes back with an empty intent id.
    /// </summary>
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

    public string SignatureHeader => "X-Payment-Signature";

    public Task<ProcessorIntent> CreateIntentAsync(ProcessorCharge charge, CancellationToken cancellationToken) =>
        Task.FromResult(new ProcessorIntent($"pi_sbx_{Digest(charge.IdempotencyKey)}"));

    // The web app's own sandbox page stands in for the processor's.
    public Task<Uri?> GetPaymentPageAsync(string intentId, CancellationToken cancellationToken) => Task.FromResult<Uri?>(null);

    public Task<ProcessorRefund> RefundAsync(string intentId, long amount, string idempotencyKey, CancellationToken cancellationToken) =>
        Task.FromResult(new ProcessorRefund($"re_sbx_{Digest(intentId + idempotencyKey)}"));

    // The sandbox keeps no record of its own, so there is nothing to compare the ledger with.
    public Task<ProcessorChargeState?> GetChargeStateAsync(string intentId, CancellationToken cancellationToken) => Task.FromResult<ProcessorChargeState?>(null);

    public Task<ProcessorPayoutAccount> OnboardPayoutAccountAsync(Guid providerId, string? existingAccountId, CancellationToken cancellationToken) =>
        // The sandbox approves at once; a real processor returns Pending until its hosted form is completed.
        Task.FromResult(new ProcessorPayoutAccount($"acct_sbx_{providerId:N}", PayoutStatus.Ready, null));

    public Task<PayoutStatus> GetPayoutStatusAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult(PayoutStatus.Ready);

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
