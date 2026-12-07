using Marketplace.Modules.Reviews.BusinessObjects;
using Marketplace.Modules.Reviews.Configuration;
using Marketplace.Modules.Reviews.DataAccess;
using Marketplace.Modules.Reviews.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Reviews.Managers;

/// <summary>
/// Verified reviews (ADR 0013): only the customer of a completed booking can review it, once.
/// Reviews cannot be edited by anyone; an admin can hide one, with a recorded reason.
/// </summary>
public interface IReviewManager
{
    /// <summary>Published reviews of an active provider, newest first, with the average. Public.</summary>
    Task<ProviderReviews> ListForProviderAsync(string slug, int? limit, CancellationToken cancellationToken);
    /// <summary>Whether the signed-in customer can review this booking, and their review once written. 404 for anyone else.</summary>
    Task<BookingReview> GetForBookingAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<ReviewView> CreateAsync(NewReview input, CancellationToken cancellationToken);

    // ---- platform staff ----
    Task<IReadOnlyList<StaffReviewView>> ListForStaffAsync(ReviewStatus? status, int? limit, CancellationToken cancellationToken);
    /// <summary>Hides or restores a review. Admin only; the reason is recorded.</summary>
    Task<StaffReviewView> ModerateAsync(Guid reviewId, bool hide, string? reason, CancellationToken cancellationToken);
}

internal sealed class ReviewManager(
    IReviewStore store, IBookingDirectory bookings, IProviderDirectory providers, IUserDirectory users, ICurrentActor actor,
    IAuditLog audit, IOutbox outbox, IOptions<ReviewsOptions> options, TimeProvider clock) : IReviewManager, IProviderRatings
{
    private const int MaxPageSize = 100;

    public async Task<ProviderReviews> ListForProviderAsync(string slug, int? limit, CancellationToken cancellationToken)
    {
        var provider = await providers.FindBySlugAsync(slug, cancellationToken);
        if (provider is not { IsActive: true }) throw Errors.NotFound("Provider not found.");
        var reviews = await store.ListPublishedAsync(provider.Id, Math.Clamp(limit ?? 20, 1, MaxPageSize), cancellationToken);
        var summary = (await GetAsync([provider.Id], cancellationToken)).GetValueOrDefault(provider.Id, new ProviderRating(null, 0));
        return new ProviderReviews(new RatingSummary(summary.Average, summary.Count), [.. reviews.Select(ToView)]);
    }

    public async Task<BookingReview> GetForBookingAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await OwnBookingAsync(bookingId, cancellationToken);
        var existing = await store.FindByBookingAsync(bookingId, cancellationToken);
        if (existing is not null) return new BookingReview(false, null, ToView(existing), existing.Status);
        var whyNot = ReviewRules.WhyNotReviewable(booking.Phase, booking.EndUtc, clock.GetUtcNow(), options.Value.WindowDays);
        return new BookingReview(whyNot is null, whyNot, null, null);
    }

    public async Task<ReviewView> CreateAsync(NewReview input, CancellationToken cancellationToken)
    {
        var booking = await OwnBookingAsync(input.BookingId, cancellationToken);
        var errors = new ValidationErrors().Optional("text", input.Text, ReviewRules.MaxTextLength);
        if (input.Rating is < 1 or > 5) errors.Add("rating", "Choose between 1 and 5 stars.");
        errors.ThrowIfAny();

        var now = clock.GetUtcNow();
        if (ReviewRules.WhyNotReviewable(booking.Phase, booking.EndUtc, now, options.Value.WindowDays) is { } whyNot)
            throw Errors.Conflict(whyNot, ReviewErrorCodes.NotReviewable);

        var author = (await users.GetAsync([booking.ConsumerUserId], cancellationToken)).GetValueOrDefault(booking.ConsumerUserId);
        var review = new Review
        {
            Id = Guid.CreateVersion7(), BookingId = booking.Id, ProviderId = booking.ProviderId, ConsumerUserId = booking.ConsumerUserId,
            Rating = input.Rating, Text = string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim(),
            AuthorName = ReviewRules.PublicName(author?.DisplayName), ServiceName = booking.ServiceName,
            Status = ReviewStatus.Published, CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        store.Add(review);
        audit.Record("review.published", "Review", review.Id.ToString(), data: new { bookingId = booking.Id, booking.ProviderId, review.Rating });
        outbox.Enqueue(ReviewEvents.Published, new
        {
            reviewId = review.Id, bookingId = booking.Id, providerId = booking.ProviderId, rating = review.Rating,
            serviceName = booking.ServiceName, reference = booking.Reference,
        });
        if (!await store.TrySaveAsync(cancellationToken))
            throw Errors.Conflict("You already reviewed this booking.", ReviewErrorCodes.AlreadyReviewed);
        return ToView(review);
    }

    public async Task<IReadOnlyList<StaffReviewView>> ListForStaffAsync(ReviewStatus? status, int? limit, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (status is { } wanted && !Enum.IsDefined(wanted)) throw Errors.Invalid("status", "Unknown status.");
        return await ToStaffViewsAsync(await store.ListForStaffAsync(status, Math.Clamp(limit ?? 50, 1, 200), cancellationToken), cancellationToken);
    }

    public async Task<StaffReviewView> ModerateAsync(Guid reviewId, bool hide, string? reason, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (actor.PlatformRole != PlatformRole.Admin) throw Errors.Forbidden();
        new ValidationErrors().Required("reason", reason, ReviewRules.MaxReasonLength).ThrowIfAny();
        var review = await store.FindAsync(reviewId, cancellationToken) ?? throw Errors.NotFound("Review not found.");
        // An admin never decides about a review they wrote themselves.
        if (review.ConsumerUserId == actor.UserId) throw Errors.Forbidden("You wrote this review, so another admin has to decide about it.");

        var wanted = hide ? ReviewStatus.Hidden : ReviewStatus.Published;
        if (review.Status != wanted)
        {
            (review.Status, review.HiddenReason, review.UpdatedAtUtc) = (wanted, hide ? reason!.Trim() : null, clock.GetUtcNow());
            audit.Record(hide ? "review.hidden" : "review.restored", "Review", review.Id.ToString(), reason!.Trim(), new { review.BookingId, review.ProviderId });
            await store.TrySaveAsync(cancellationToken);
        }
        return (await ToStaffViewsAsync([review], cancellationToken))[0];
    }

    // ---- IProviderRatings ------------------------------------------------------------------

    public async Task<IReadOnlyDictionary<Guid, ProviderRating>> GetAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken) =>
        (await store.SumPublishedAsync(providerIds, cancellationToken)).ToDictionary(sum => sum.Key, sum =>
        {
            var summary = ReviewRules.Summarize(sum.Value.Total, sum.Value.Count);
            return new ProviderRating(summary.Average, summary.Count);
        });

    // ---- helpers ---------------------------------------------------------------------------

    /// <summary>The booking, for the customer who made it. Anyone else is told it does not exist.</summary>
    private async Task<BookingRef> OwnBookingAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var userId = actor.UserId ?? throw Errors.Unauthenticated();
        var booking = await bookings.FindAsync(bookingId, cancellationToken);
        return booking is not null && booking.ConsumerUserId == userId ? booking : throw Errors.NotFound("Booking not found.");
    }

    private void RequireStaff()
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
    }

    private static ReviewView ToView(Review r) => new(r.Id, r.Rating, r.Text, r.AuthorName, r.ServiceName, r.CreatedAtUtc);

    private async Task<IReadOnlyList<StaffReviewView>> ToStaffViewsAsync(IReadOnlyList<Review> reviews, CancellationToken cancellationToken)
    {
        var booked = await bookings.GetAsync([.. reviews.Select(r => r.BookingId)], cancellationToken);
        return [.. reviews.Select(r =>
        {
            var booking = booked.GetValueOrDefault(r.BookingId);
            return new StaffReviewView(r.Id, r.BookingId, booking?.Reference ?? "", r.ProviderId, booking?.ProviderName ?? "", r.Rating, r.Text,
                r.AuthorName, r.Status, r.HiddenReason, r.CreatedAtUtc);
        })];
    }
}
