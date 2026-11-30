using System.ComponentModel.DataAnnotations;
using Marketplace.SharedKernel.Configuration;

namespace Marketplace.Api.Configuration;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>OIDC issuer that signs access tokens. Differs per deployment.</summary>
    [Required, Url, SuppliedAtDeploy]
    public string Authority { get; set; } = "";

    [Required]
    public string Audience { get; set; } = "";

    public bool RequireAdminMfa { get; set; }

    /// <summary>Local sandbox issuer with fictional users. Must be false outside Development.</summary>
    public bool SandboxEnabled { get; set; }
}
