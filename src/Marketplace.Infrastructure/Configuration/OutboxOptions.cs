using System.ComponentModel.DataAnnotations;

namespace Marketplace.Infrastructure.Configuration;

/// <summary>How queued events (notifications, follow-up work) are delivered.</summary>
public sealed class OutboxOptions
{
    public const string Section = "Outbox";

    /// <summary>Seconds between delivery runs of the background service. 0 switches the service off (tests deliver by hand).</summary>
    [Range(0, 3600)]
    public int PollSeconds { get; set; }

    /// <summary>Most events delivered in one run.</summary>
    [Range(1, 500)]
    public int BatchSize { get; set; }

    /// <summary>Attempts before an event is set aside for support (dead-lettered).</summary>
    [Range(1, 20)]
    public int MaxAttempts { get; set; }

    /// <summary>Wait before the second attempt; it doubles with each further attempt.</summary>
    [Range(1, 3600)]
    public int RetryBaseSeconds { get; set; }
}
