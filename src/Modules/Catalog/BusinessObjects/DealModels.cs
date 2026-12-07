using Marketplace.SharedKernel.Errors;

namespace Marketplace.Modules.Catalog.BusinessObjects;

public enum DealState
{
    /// <summary>Published but not started yet.</summary>
    Scheduled = 0,
    /// <summary>In force: prices of its service are reduced.</summary>
    Live = 1,
    /// <summary>Ran out, or was ended by the provider.</summary>
    Ended = 2,
}

public sealed record NewDeal(Guid? ServiceId, string? Title, int PercentOff, DateTimeOffset? StartsAtUtc, DateTimeOffset? EndsAtUtc);

/// <summary>A deal as its provider sees it.</summary>
public sealed record DealView(
    Guid Id, Guid ProviderId, Guid ServiceId, string ServiceName, string Title, int PercentOff,
    DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc, DealState State);

/// <summary>A deal in force, as anyone may see it.</summary>
/// <param name="FromAmount">The service's lowest price with the deal applied; null when it has none.</param>
public sealed record PublicDeal(
    Guid Id, Guid ProviderId, Guid ServiceId, string ServiceName, string CategorySlug, string Title, int PercentOff,
    DateTimeOffset EndsAtUtc, long? FromAmount, string Currency);

public static class DealErrorCodes
{
    public const string ServiceHasDeal = "deal.service_has_deal";
}

public static class DealRules
{
    public const int MaxTitleLength = 80;
    public const int MinPercentOff = 5;
    public const int MaxPercentOff = 70;
    public const int MaxDays = 90;

    public static DealState StateOf(DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, DateTimeOffset? endedAtUtc, DateTimeOffset now) =>
        endedAtUtc is not null || endsAtUtc <= now ? DealState.Ended : startsAtUtc > now ? DealState.Scheduled : DealState.Live;

    /// <summary>Checks a new deal. A missing start means "now".</summary>
    public static void Validate(NewDeal deal, DateTimeOffset now, ValidationErrors errors)
    {
        errors.Required("title", deal.Title, MaxTitleLength);
        if (deal.ServiceId is null) errors.Add("serviceId", "Choose the service the deal is for.");
        if (deal.PercentOff is < MinPercentOff or > MaxPercentOff) errors.Add("percentOff", $"Enter a discount between {MinPercentOff} and {MaxPercentOff} percent.");
        var starts = deal.StartsAtUtc ?? now;
        if (deal.EndsAtUtc is not { } ends) errors.Add("endsAtUtc", "Choose when the deal ends.");
        else if (ends <= now || ends <= starts) errors.Add("endsAtUtc", "The deal has to end after it starts, and in the future.");
        else if (ends - starts > TimeSpan.FromDays(MaxDays)) errors.Add("endsAtUtc", $"A deal can run for at most {MaxDays} days.");
    }

    /// <summary>The words of the price line a deal adds, for example "Deal: Spring clean (20% off)".</summary>
    public static string LineLabel(string title, int percentOff) => $"Deal: {title} ({percentOff}% off)";
}
