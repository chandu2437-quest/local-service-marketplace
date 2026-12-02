using System.ComponentModel.DataAnnotations;

namespace Marketplace.Modules.Pricing.Configuration;

public sealed class PricingOptions
{
    public const string Section = "Pricing";

    /// <summary>ISO 4217 code of the one currency the marketplace trades in.</summary>
    [Required, RegularExpression("^[A-Z]{3}$")]
    public string Currency { get; set; } = "";

    /// <summary>How long a quoted price stays valid.</summary>
    [Range(5, 7 * 24 * 60)]
    public int QuoteValidMinutes { get; set; }
}
