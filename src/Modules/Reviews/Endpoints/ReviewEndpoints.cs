using Marketplace.Modules.Reviews.BusinessObjects;
using Marketplace.Modules.Reviews.Contracts;
using Marketplace.Modules.Reviews.Managers;
using Marketplace.SharedKernel.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Marketplace.Modules.Reviews.Endpoints;

internal static class ReviewEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/providers/{slug}/reviews", async Task<Ok<ProviderReviewsResponse>> (string slug, int? limit, IReviewManager manager, CancellationToken ct) =>
            {
                var reviews = await manager.ListForProviderAsync(slug, limit, ct);
                return TypedResults.Ok(new ProviderReviewsResponse(reviews.Summary.Average, reviews.Summary.Count, [.. reviews.Reviews.Select(ToResponse)]));
            })
            .WithName("ListProviderReviews").WithTags("Reviews")
            .WithSummary("Published reviews of an active provider, newest first, with the average rating. Every review is from a completed booking.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var reviews = endpoints.MapGroup("/reviews").WithTags("Reviews").RequireAuthorization();

        reviews.MapPost("", async Task<Created<ReviewResponse>> (CreateReviewRequest body, IReviewManager manager, CancellationToken ct) =>
            {
                var review = await manager.CreateAsync(new NewReview(body.BookingId, body.Rating, body.Text), ct);
                return TypedResults.Created((string?)null, ToResponse(review));
            })
            .WithName("CreateReview")
            .WithSummary("The customer of a completed booking reviews it, once. 409 review.not_reviewable or review.already_reviewed otherwise.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        reviews.MapGet("/bookings/{bookingId:guid}", async Task<Ok<BookingReviewResponse>> (Guid bookingId, IReviewManager manager, CancellationToken ct) =>
            {
                var state = await manager.GetForBookingAsync(bookingId, ct);
                return TypedResults.Ok(new BookingReviewResponse(state.CanReview, state.WhyNot, state.Review is null ? null : ToResponse(state.Review), state.Status));
            })
            .WithName("GetBookingReview").WithSummary("Whether the signed-in customer can review their booking, and their review once written.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var admin = endpoints.MapGroup("/admin/reviews").WithTags("Admin");

        admin.MapGet("", async Task<Ok<StaffReviewResponse[]>> (ReviewStatus? status, int? limit, IReviewManager manager, CancellationToken ct) =>
                TypedResults.Ok((await manager.ListForStaffAsync(status, limit, ct)).Select(ToResponse).ToArray()))
            .WithName("AdminListReviews").RequireAuthorization(Policies.PlatformStaff)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/{reviewId:guid}/hide", async Task<Ok<StaffReviewResponse>> (Guid reviewId, ModerateReviewRequest body, IReviewManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ModerateAsync(reviewId, hide: true, body.Reason, ct))))
            .WithName("AdminHideReview").RequireAuthorization(Policies.PlatformAdmin)
            .WithSummary("Takes a review down. It is kept, with the reason, and can be restored.")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/{reviewId:guid}/restore", async Task<Ok<StaffReviewResponse>> (Guid reviewId, ModerateReviewRequest body, IReviewManager manager, CancellationToken ct) =>
                TypedResults.Ok(ToResponse(await manager.ModerateAsync(reviewId, hide: false, body.Reason, ct))))
            .WithName("AdminRestoreReview").RequireAuthorization(Policies.PlatformAdmin)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static ReviewResponse ToResponse(ReviewView r) => new(r.Id, r.Rating, r.Text, r.AuthorName, r.ServiceName, r.CreatedAtUtc);

    private static StaffReviewResponse ToResponse(StaffReviewView r) => new(
        r.Id, r.BookingId, r.BookingReference, r.ProviderId, r.ProviderName, r.Rating, r.Text, r.AuthorName, r.Status, r.HiddenReason, r.CreatedAtUtc);
}
