using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Identity.Configuration;

public sealed class AuthOptions
{
    public const string Section = "Auth";
    public const int MinimumSigningKeyLength = 32;

    /// <summary>
    /// True: the platform is its own identity provider (ASP.NET Core Identity) and signs
    /// access tokens itself. False: tokens come from an external OIDC provider such as Okta,
    /// configured through <see cref="Authority"/>.
    /// </summary>
    public bool LocalIdentityEnabled { get; set; }

    /// <summary>External OIDC issuer. Required when local identity is disabled.</summary>
    [Url, SuppliedAtDeploy, OptionalSetting]
    public string? Authority { get; set; }

    [Required]
    public string Audience { get; set; } = "";

    /// <summary>Key that signs locally issued access tokens. Required when local identity is enabled.</summary>
    [SuppliedAtDeploy, OptionalSetting]
    public string? SigningKey { get; set; }

    /// <summary>Lifetime of a locally issued access token.</summary>
    [Range(5, 1440)]
    public int AccessTokenMinutes { get; set; }

    /// <summary>Admin and support roles only take effect when the sign-in used MFA.</summary>
    public bool RequireAdminMfa { get; set; }

    /// <summary>
    /// Shared password of the fictional sample accounts. Setting it enables the sample
    /// accounts; only allowed in Development.
    /// </summary>
    [SuppliedAtDeploy, OptionalSetting]
    public string? DemoAccountPassword { get; set; }

    public bool DemoAccountsEnabled => !string.IsNullOrEmpty(DemoAccountPassword);
}

/// <summary>Cross-field rules the data annotations cannot express. Checked at startup.</summary>
internal sealed class AuthOptionsValidator(IHostEnvironment environment) : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        var failures = new List<string>();
        if (options.LocalIdentityEnabled)
        {
            if ((options.SigningKey?.Length ?? 0) < AuthOptions.MinimumSigningKeyLength)
                failures.Add($"Auth:SigningKey must be at least {AuthOptions.MinimumSigningKeyLength} characters when Auth:LocalIdentityEnabled is true.");
        }
        else if (string.IsNullOrWhiteSpace(options.Authority))
        {
            failures.Add("Auth:Authority is required when Auth:LocalIdentityEnabled is false.");
        }

        if (options.DemoAccountsEnabled && !environment.IsDevelopment())
            failures.Add("Auth:DemoAccountPassword may only be set in the Development environment.");
        if (options.DemoAccountsEnabled && !options.LocalIdentityEnabled)
            failures.Add("Auth:DemoAccountPassword requires Auth:LocalIdentityEnabled.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
