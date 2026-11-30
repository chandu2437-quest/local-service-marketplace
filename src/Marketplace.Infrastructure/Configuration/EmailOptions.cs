using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Infrastructure.Configuration;

public sealed class EmailOptions
{
    public const string Section = "Email";
    public const string SandboxProvider = "Sandbox";

    /// <summary>Which adapter sends email. Only "Sandbox" exists so far.</summary>
    [Required, AllowedValues(SandboxProvider)]
    public string Provider { get; set; } = "";

    [Required, EmailAddress]
    public string FromAddress { get; set; } = "";
}

internal sealed class EmailOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options) =>
        options.Provider == EmailOptions.SandboxProvider && environment.IsProduction()
            ? ValidateOptionsResult.Fail(
                "Email:Provider 'Sandbox' does not deliver email and cannot be used in Production. Configure a real email provider first.")
            : ValidateOptionsResult.Success;
}
