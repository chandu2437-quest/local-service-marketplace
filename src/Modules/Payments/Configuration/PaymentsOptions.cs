using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.Configuration;

public sealed class PaymentsOptions
{
    public const string Section = "Payments";
    public const string SandboxProvider = "Sandbox";
    public const int MinimumSecretLength = 32;

    /// <summary>Which processor adapter takes payments. Only "Sandbox" exists so far (no real money moves).</summary>
    [Required, AllowedValues(SandboxProvider)]
    public string Provider { get; set; } = "";

    /// <summary>Shared secret that signs processor webhooks.</summary>
    [Required, SuppliedAtDeploy]
    public string WebhookSecret { get; set; } = "";

    /// <summary>Marketplace commission on a completed job, in hundredths of a percent (800 = 8%). Frozen on each booking.</summary>
    [Range(0, 5000)]
    public int CommissionBasisPoints { get; set; }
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
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
