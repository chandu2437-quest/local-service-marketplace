using System.ComponentModel.DataAnnotations;

namespace Marketplace.Api.Configuration;

public sealed class RateLimitOptions
{
    public const string Section = "RateLimit";

    /// <summary>Requests per minute allowed per client address across the API.</summary>
    [Range(1, 100_000)]
    public int RequestsPerMinute { get; set; }

    /// <summary>Stricter limit for sign-in endpoints.</summary>
    [Range(1, 100_000)]
    public int AuthRequestsPerMinute { get; set; }
}
