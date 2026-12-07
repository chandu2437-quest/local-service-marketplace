using System.ComponentModel.DataAnnotations;

namespace Marketplace.Modules.Reviews.Configuration;

public sealed class ReviewsOptions
{
    public const string Section = "Reviews";

    /// <summary>How long after a job a customer can still review it.</summary>
    [Range(1, 365)]
    public int WindowDays { get; set; }
}
