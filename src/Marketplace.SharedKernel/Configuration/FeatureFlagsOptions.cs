namespace Marketplace.SharedKernel.Configuration;

/// <summary>
/// Feature flags. Inject <c>IOptions&lt;FeatureFlagsOptions&gt;</c> wherever a flag is needed.
/// Adding a flag here forces every environment to state its value, or the build fails.
/// </summary>
public sealed class FeatureFlagsOptions
{
    public const string Section = "FeatureFlags";

    /// <summary>Customer requests and provider offers (Sprint 5).</summary>
    public bool CustomerRequests { get; set; }
    /// <summary>Local deals (Sprint 6).</summary>
    public bool LocalDeals { get; set; }
    /// <summary>Utility plan comparison (phase 2).</summary>
    public bool UtilityComparison { get; set; }
}
