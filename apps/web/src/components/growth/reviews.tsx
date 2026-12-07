import { formatDayIn, ratingSentence, stars, type ProviderReviews, type Review } from "@/business-objects/growth";
import { staffTimeZone } from "@/business-objects/operations";

/** Stars with the same thing in words: the stars are decoration for screen readers. */
export function Stars({ rating }: { rating: number | string }) {
  return (
    <span>
      <span aria-hidden="true" className="tracking-wide text-accent-amber">
        {stars(rating)}
      </span>
      <span className="sr-only">{Number(rating)} out of 5 stars</span>
    </span>
  );
}

export function ReviewCard({ review }: { review: Review }) {
  return (
    <article className="rounded-xl border border-border p-4">
      <p className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <Stars rating={review.rating} />
        <span className="text-sm font-medium">{review.authorName}</span>
        <span className="text-sm text-muted">
          {review.serviceName}, {formatDayIn(review.createdAtUtc, staffTimeZone)}
        </span>
      </p>
      {review.text ? <p className="mt-2 whitespace-pre-wrap text-sm">{review.text}</p> : null}
    </article>
  );
}

/** The storefront's reviews: the average in words, then the reviews, newest first. */
export function ReviewList({ reviews }: { reviews: ProviderReviews }) {
  const sentence = ratingSentence(reviews.average, reviews.count);
  if (!sentence) return <p className="text-sm text-muted">No reviews yet. Only customers who booked and had the job done can write one.</p>;
  return (
    <div className="grid gap-3">
      <p className="flex flex-wrap items-center gap-x-3 text-base font-semibold">
        <Stars rating={reviews.average ?? 0} />
        {sentence}
      </p>
      <p className="text-sm text-muted">Every review is from a customer who booked here and had the job done.</p>
      <ul className="grid gap-3 md:grid-cols-2">
        {reviews.reviews.map((review) => (
          <li key={review.id}>
            <ReviewCard review={review} />
          </li>
        ))}
      </ul>
    </div>
  );
}
