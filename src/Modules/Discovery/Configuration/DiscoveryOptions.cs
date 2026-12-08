using System.ComponentModel.DataAnnotations;

namespace Marketplace.Modules.Discovery.Configuration;

public sealed class DiscoveryOptions
{
    public const string Section = "Discovery";

    /// <summary>Search results per page when the caller does not ask for a size.</summary>
    [Range(1, 100)]
    public int PageSize { get; set; }

    [Range(1, 100)]
    public int MaxPageSize { get; set; }

    /// <summary>How far beyond a provider's stated service radius "nearby" results may reach.</summary>
    [Range(0, 100)]
    public int NearbyExtraKm { get; set; }

    /// <summary>Most services that can be compared side by side.</summary>
    [Range(2, 6)]
    public int MaxCompare { get; set; }

    /// <summary>
    /// Where businesses that have not joined come from: "None" (off) or "Sandbox" (invented samples).
    /// A real source is fetched on demand and costs money per search.
    /// </summary>
    [Required, RegularExpression("^(None|Sandbox)$")]
    public string OutsideListingsProvider { get; set; } = "";

    /// <summary>Most outside businesses shown for one search.</summary>
    [Range(1, 20)]
    public int OutsideListingsMax { get; set; }
}
