using System.ComponentModel.DataAnnotations;

namespace Marketplace.Api.Configuration;

public sealed class WebClientOptions
{
    public const string Section = "WebClient";

    /// <summary>Origins of the Next.js app allowed to call the API from a browser.</summary>
    [Required, MinLength(1)]
    public string[] AllowedOrigins { get; set; } = [];
}
