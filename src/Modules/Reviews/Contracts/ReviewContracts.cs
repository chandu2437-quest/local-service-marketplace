using Marketplace.Modules.Reviews.BusinessObjects;

namespace Marketplace.Modules.Reviews.Contracts;

/// <param name="Rating">1 (poor) to 5 (excellent).</param>
public sealed record CreateReviewRequest(Guid BookingId, int Rating, string? Text);

/// <param name="AuthorName">First name and initial, for example "Erin E.".</param>
public sealed record ReviewResponse(Guid Id, int Rating, string? Text, string AuthorName, string ServiceName, DateTimeOffset CreatedAtUtc);

/// <param name="Average">To one decimal; null while there are no reviews.</param>
public sealed record ProviderReviewsResponse(decimal? Average, int Count, IReadOnlyList<ReviewResponse> Reviews);

/// <param name="CanReview">The job is completed, recent enough and not reviewed yet.</param>
/// <param name="WhyNot">Why it cannot be reviewed now, when it cannot and has no review.</param>
/// <param name="Status">Of the customer's own review: Hidden when an admin took it down.</param>
public sealed record BookingReviewResponse(bool CanReview, string? WhyNot, ReviewResponse? Review, ReviewStatus? Status);

public sealed record StaffReviewResponse(
    Guid Id, Guid BookingId, string BookingReference, Guid ProviderId, string ProviderName, int Rating, string? Text, string AuthorName,
    ReviewStatus Status, string? HiddenReason, DateTimeOffset CreatedAtUtc);

public sealed record ModerateReviewRequest(string? Reason);
