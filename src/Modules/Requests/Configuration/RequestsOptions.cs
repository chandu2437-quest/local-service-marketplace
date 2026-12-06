using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Requests.Configuration;

/// <summary>Customer requests and provider offers. All of these are business rules the founder can change.</summary>
public sealed class RequestsOptions
{
    public const string Section = "Requests";

    /// <summary>Days a request stays open for offers.</summary>
    [Range(1, 60)]
    public int OpenDays { get; set; }

    /// <summary>Providers invited when a request is published, and again each time it is widened.</summary>
    [Range(1, 10)]
    public int InitialMatchCount { get; set; }

    /// <summary>Most providers ever invited to one request.</summary>
    [Range(1, 50)]
    public int MaxMatchCount { get; set; }

    /// <summary>Hours without any offer before more providers are invited.</summary>
    [Range(1, 720)]
    public int ExpandAfterHours { get; set; }

    /// <summary>Requests one consumer may have open at a time (a spam control).</summary>
    [Range(1, 50)]
    public int MaxOpenPerConsumer { get; set; }

    /// <summary>Longest time an offer may stay valid.</summary>
    [Range(1, 60)]
    public int MaxOfferValidDays { get; set; }

    /// <summary>Seconds between runs of the background sweep that expires and widens requests. 0 switches it off.</summary>
    [Range(0, 86400)]
    public int SweepSeconds { get; set; }
}

internal sealed class RequestsOptionsValidator : IValidateOptions<RequestsOptions>
{
    public ValidateOptionsResult Validate(string? name, RequestsOptions options) =>
        options.MaxMatchCount < options.InitialMatchCount
            ? ValidateOptionsResult.Fail("Requests:MaxMatchCount must be at least Requests:InitialMatchCount.")
            : ValidateOptionsResult.Success;
}
