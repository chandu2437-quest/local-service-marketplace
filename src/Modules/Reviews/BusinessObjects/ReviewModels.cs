using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Reviews.BusinessObjects;

public enum ReviewStatus
{
    Published = 0,
    /// <summary>Taken down by an admin; kept, with the reason, so the decision can be reversed.</summary>
    Hidden = 1,
}

public sealed record NewReview(Guid BookingId, int Rating, string? Text);

/// <summary>A review as anyone may read it. The author is shown by first name and initial only.</summary>
public sealed record ReviewView(Guid Id, int Rating, string? Text, string AuthorName, string ServiceName, DateTimeOffset CreatedAtUtc);

/// <param name="Average">One decimal; null while there are no published reviews.</param>
public sealed record RatingSummary(decimal? Average, int Count);

public sealed record ProviderReviews(RatingSummary Summary, IReadOnlyList<ReviewView> Reviews);

/// <summary>What a customer can do about reviewing one of their bookings.</summary>
/// <param name="CanReview">True when the job is done, recent enough and not reviewed yet.</param>
/// <param name="Review">Their review, once written (also when an admin has hidden it).</param>
public sealed record BookingReview(bool CanReview, string? WhyNot, ReviewView? Review, ReviewStatus? Status);

/// <summary>A review as platform staff see it.</summary>
public sealed record StaffReviewView(
    Guid Id, Guid BookingId, string BookingReference, Guid ProviderId, string ProviderName, int Rating, string? Text, string AuthorName,
    ReviewStatus Status, string? HiddenReason, DateTimeOffset CreatedAtUtc);

public static class ReviewErrorCodes
{
    public const string NotReviewable = "review.not_reviewable";
    public const string AlreadyReviewed = "review.already_reviewed";
}

public static class ReviewEvents
{
    public const string Published = "review.published";
}

public static class ReviewRules
{
    public const int MaxTextLength = 2000;
    public const int MaxReasonLength = 500;

    /// <summary>Why a booking cannot be reviewed now; null when it can. Only finished jobs earn a review.</summary>
    public static string? WhyNotReviewable(BookingPhase phase, DateTimeOffset endUtc, DateTimeOffset now, int windowDays) => phase switch
    {
        BookingPhase.Completed when now <= endUtc.AddDays(windowDays) => null,
        BookingPhase.Completed => $"Reviews can be written up to {windowDays} days after the job.",
        BookingPhase.Cancelled or BookingPhase.Expired => "Only completed jobs can be reviewed.",
        _ => "You can review this job once it is completed.",
    };

    /// <summary>How an author is shown publicly: first name and the initial of the last, for example "Erin E.".</summary>
    public static string PublicName(string? displayName)
    {
        var parts = (displayName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // An email address used as a name is never shown.
        if (parts.Length == 0 || parts[0].Contains('@')) return "A customer";
        return parts.Length == 1 ? parts[0] : $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }

    /// <summary>The average of published ratings to one decimal; null without any.</summary>
    public static RatingSummary Summarize(long ratingTotal, int count) =>
        count <= 0 ? new RatingSummary(null, 0) : new RatingSummary(Math.Round((decimal)ratingTotal / count, 1, MidpointRounding.AwayFromZero), count);
}
