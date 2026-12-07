import type { components } from "@/data-objects/api";
import { toInt } from "@/business-objects/money";

export type Review = components["schemas"]["ReviewResponse"];
export type ProviderReviews = components["schemas"]["ProviderReviewsResponse"];
export type BookingReview = components["schemas"]["BookingReviewResponse"];
export type Deal = components["schemas"]["DealResponse"];
export type DealState = components["schemas"]["DealState"];
export type PublicDeal = components["schemas"]["PublicDealResponse"];
export type ProviderSummary = components["schemas"]["ProviderDashboardResponse"];
export type RevenueReport = components["schemas"]["RevenueReportResponse"];

/** What each number of stars means, best first, for the rating question. */
export const ratingChoices: { value: string; label: string }[] = [
  { value: "5", label: "5 stars: excellent" },
  { value: "4", label: "4 stars: good" },
  { value: "3", label: "3 stars: okay" },
  { value: "2", label: "2 stars: poor" },
  { value: "1", label: "1 star: bad" },
];

/** Stars as text, for example 4 -> "★★★★☆". Always paired with words for screen readers. */
export function stars(rating: number | string): string {
  const filled = Math.min(5, Math.max(0, Math.round(Number(rating))));
  return "★".repeat(filled) + "☆".repeat(5 - filled);
}

/** "4.5 out of 5 from 12 reviews", or null without reviews. */
export function ratingSentence(average: number | string | null | undefined, count: number | string): string | null {
  const reviews = toInt(count);
  if (average === null || average === undefined || reviews === 0) return null;
  return `${Number(average).toFixed(1)} out of 5 from ${reviews} ${reviews === 1 ? "review" : "reviews"}`;
}

const dealWords: Record<DealState, string> = { Scheduled: "Starts later", Live: "Running", Ended: "Ended" };
export const dealStateLabel = (state: DealState): string => dealWords[state];
export const dealStateTone = (state: DealState): "neutral" | "positive" | "attention" => (state === "Live" ? "positive" : state === "Scheduled" ? "attention" : "neutral");

/** A day as people read it, in a given time zone: "Dec 21, 2026". */
export function formatDayIn(utc: string, timeZone: string): string {
  return new Intl.DateTimeFormat("en-US", { dateStyle: "medium", timeZone }).format(new Date(utc));
}

/** "2026-12-01" -> "December 2026". */
export function formatMonth(month: string): string {
  return new Intl.DateTimeFormat("en-US", { month: "long", year: "numeric", timeZone: "UTC" }).format(new Date(`${month}T00:00:00Z`));
}

/** What share of the first number the second is, as a whole percent; null when there is nothing to divide by. */
export function share(whole: number | string, part: number | string): string | null {
  const total = toInt(whole);
  return total <= 0 ? null : `${Math.round((toInt(part) / total) * 100)}%`;
}

/** The last moment of a calendar day in a time zone, as UTC: a deal that "ends on the 21st" runs through that day. */
export function endOfDayUtc(date: string, timeZone: string, toUtc: (date: string, time: string, timeZone: string) => string | null): string | null {
  const start = toUtc(date, "00:00", timeZone);
  return start ? new Date(new Date(start).getTime() + 24 * 60 * 60 * 1000).toISOString() : null;
}
