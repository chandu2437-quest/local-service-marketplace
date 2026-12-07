using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.Configuration;

public sealed class PaymentsOptions
{
    public const string Section = "Payments";
    public const string SandboxProvider = "Sandbox";
    public const string StripeProvider = "Stripe";
    public const int MinimumSecretLength = 32;

    /// <summary>Which processor adapter takes payments: "Sandbox" (no real money moves) or "Stripe".</summary>
    [Required, AllowedValues(SandboxProvider, StripeProvider)]
    public string Provider { get; set; } = "";

    /// <summary>Secret that signs processor webhooks. For Stripe, the endpoint's signing secret (whsec_...).</summary>
    [Required, SuppliedAtDeploy]
    public string WebhookSecret { get; set; } = "";

    /// <summary>Stripe secret or restricted key. Required for that provider; a test-mode key outside Production.</summary>
    [SuppliedAtDeploy, OptionalSetting]
    public string? StripeSecretKey { get; set; }

    /// <summary>The web app's public address, where the processor's hosted pages send people back. Required for Stripe.</summary>
    [Url, SuppliedAtDeploy, OptionalSetting]
    public string? ReturnBaseUrl { get; set; }

    /// <summary>Marketplace commission on a completed job, in hundredths of a percent (800 = 8%). Frozen on each booking.</summary>
    [Range(0, 5000)]
    public int CommissionBasisPoints { get; set; }

    /// <summary>Refunds an admin issues at or above this amount (minor units) need a second admin. Zero: every refund does.</summary>
    [Range(0, long.MaxValue)]
    public long RefundApprovalThreshold { get; set; }

    /// <summary>How often reconciliation runs by itself. Zero: only when an admin starts it.</summary>
    [Range(0, 7 * 24)]
    public int ReconciliationHours { get; set; }

    /// <summary>Reconciliation checks the payments that changed in this many days, and those the last run found wrong.</summary>
    [Range(1, 366)]
    public int ReconciliationWindowDays { get; set; }
}

internal sealed class PaymentsOptionsValidator(IHostEnvironment environment) : IValidateOptions<PaymentsOptions>
{
    public ValidateOptionsResult Validate(string? name, PaymentsOptions options)
    {
        var failures = new List<string>();
        if (options.Provider == PaymentsOptions.SandboxProvider && environment.IsProduction())
            failures.Add("Payments:Provider 'Sandbox' takes no real payments and cannot be used in Production. Configure a real processor first.");
        if (options.WebhookSecret.Length is > 0 and < PaymentsOptions.MinimumSecretLength)
            failures.Add($"Payments:WebhookSecret must be at least {PaymentsOptions.MinimumSecretLength} characters.");
        if (options.Provider == PaymentsOptions.StripeProvider) ValidateStripe(options, failures);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private void ValidateStripe(PaymentsOptions options, List<string> failures)
    {
        var key = options.StripeSecretKey ?? "";
        var live = key.StartsWith("sk_live_", StringComparison.Ordinal) || key.StartsWith("rk_live_", StringComparison.Ordinal);
        var test = key.StartsWith("sk_test_", StringComparison.Ordinal) || key.StartsWith("rk_test_", StringComparison.Ordinal);
        if (!live && !test)
            failures.Add("Payments:StripeSecretKey is required when Payments:Provider is 'Stripe' and must be a Stripe secret or restricted key.");
        // Real money moves only in Production, and Production never runs on test money.
        else if (live && !environment.IsProduction())
            failures.Add("Payments:StripeSecretKey is a live key. Outside Production use a test-mode key, so no real money moves.");
        else if (test && environment.IsProduction())
            failures.Add("Payments:StripeSecretKey is a test-mode key and cannot be used in Production.");
        if (!options.WebhookSecret.StartsWith("whsec_", StringComparison.Ordinal))
            failures.Add("Payments:WebhookSecret must be the Stripe webhook endpoint's signing secret (whsec_...) when Payments:Provider is 'Stripe'.");
        if (string.IsNullOrWhiteSpace(options.ReturnBaseUrl))
            failures.Add("Payments:ReturnBaseUrl is required when Payments:Provider is 'Stripe'.");
    }
}
