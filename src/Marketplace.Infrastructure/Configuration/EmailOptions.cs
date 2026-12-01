using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure.Configuration;

public sealed class EmailOptions
{
    public const string Section = "Email";
    public const string SandboxProvider = "Sandbox";
    public const string AzureProvider = "AzureCommunicationServices";

    /// <summary>Which adapter sends email: "Sandbox" (stores messages) or "AzureCommunicationServices".</summary>
    [Required, AllowedValues(SandboxProvider, AzureProvider)]
    public string Provider { get; set; } = "";

    [Required, EmailAddress]
    public string FromAddress { get; set; } = "";

    /// <summary>Azure Communication Services connection string. Required for that provider.</summary>
    [SuppliedAtDeploy, OptionalSetting]
    public string? ConnectionString { get; set; }
}

internal sealed class EmailOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (options.Provider == EmailOptions.SandboxProvider && environment.IsProduction())
            return ValidateOptionsResult.Fail(
                "Email:Provider 'Sandbox' does not deliver email and cannot be used in Production. Configure a real email provider first.");
        if (options.Provider == EmailOptions.AzureProvider && string.IsNullOrWhiteSpace(options.ConnectionString))
            return ValidateOptionsResult.Fail(
                $"Email:ConnectionString is required when Email:Provider is '{EmailOptions.AzureProvider}'.");
        return ValidateOptionsResult.Success;
    }
}
