import type { components } from "@/data-objects/api";
import { formatMoney, toInt } from "@/business-objects/money";

export type ServiceRequest = components["schemas"]["RequestResponse"];
export type RequestOffer = components["schemas"]["OfferResponse"];
export type Opportunity = components["schemas"]["OpportunityResponse"];
export type RequestStatus = components["schemas"]["RequestStatus"];
export type OfferStatus = components["schemas"]["OfferStatus"];

type Tone = "neutral" | "positive" | "attention" | "critical";

const requestWords: Record<RequestStatus, string> = {
  Open: "Looking for providers",
  Matched: "Waiting for offers",
  OffersReceived: "Offers received",
  Accepted: "Offer accepted",
  Booked: "Booked",
  Withdrawn: "Withdrawn",
  Expired: "Expired",
};

export const requestStatusLabel = (status: RequestStatus): string => requestWords[status];

export function requestStatusTone(status: RequestStatus): Tone {
  if (status === "Booked") return "positive";
  if (status === "OffersReceived" || status === "Accepted") return "attention";
  return "neutral";
}

/** What the consumer should know or do next. */
export function requestExplanation(request: Pick<ServiceRequest, "status" | "invitedProviders">): string {
  switch (request.status) {
    case "Open":
      return "No provider near you offers this yet. We keep looking and will email you when someone answers.";
    case "Matched":
      return `We asked ${request.invitedProviders} ${request.invitedProviders === 1 ? "provider" : "providers"} near you. Offers are emailed to you as they arrive.`;
    case "OffersReceived":
      return "Compare the offers below and accept the one you want.";
    case "Accepted":
      return "You accepted an offer. Choose a time and pay to book it; until then nothing is booked.";
    case "Booked":
      return "Your booking is confirmed. The other offers are closed.";
    case "Withdrawn":
      return "You withdrew this request.";
    default:
      return "This request ran out of time. You can post it again.";
  }
}

const offerWords: Record<OfferStatus, string> = {
  Sent: "Waiting for an answer",
  Accepted: "Accepted",
  Declined: "Declined",
  Withdrawn: "Withdrawn",
  Expired: "Expired",
  Closed: "Closed",
};

export const offerStatusLabel = (status: OfferStatus): string => offerWords[status];

export function offerStatusTone(status: OfferStatus): Tone {
  if (status === "Accepted") return "positive";
  if (status === "Sent") return "attention";
  return "neutral";
}

/** "$100.00 to $150.00", "up to $150.00", "from $100.00" or null when no budget was given. */
export function formatBudget(min: number | string | null, max: number | string | null, currency: string): string | null {
  const [low, high] = [min === null ? null : toInt(min), max === null ? null : toInt(max)];
  if (low !== null && high !== null) return low === high ? formatMoney(low, currency) : `${formatMoney(low, currency)} to ${formatMoney(high, currency)}`;
  if (high !== null) return `up to ${formatMoney(high, currency)}`;
  if (low !== null) return `from ${formatMoney(low, currency)}`;
  return null;
}

/** A calendar date ("2026-12-12") in words, without shifting it across time zones. */
export function formatDate(date: string): string {
  return new Intl.DateTimeFormat("en-US", { weekday: "long", month: "long", day: "numeric", timeZone: "UTC" }).format(new Date(`${date}T00:00:00Z`));
}

/** A moment in words, in the given time zone (the reader's region is not known on the server, so the zone is named). */
export function formatDeadline(utc: string, timeZone = "America/Chicago"): string {
  return new Intl.DateTimeFormat("en-US", { weekday: "short", month: "short", day: "numeric", hour: "numeric", minute: "2-digit", timeZone, timeZoneName: "short" }).format(
    new Date(utc),
  );
}

/** The offers worth comparing first: accepted, then waiting (cheapest first), then the rest. */
export function sortOffers(offers: RequestOffer[]): RequestOffer[] {
  const rank = (offer: RequestOffer) => (offer.status === "Accepted" ? 0 : offer.status === "Sent" ? 1 : 2);
  return [...offers].sort((a, b) => rank(a) - rank(b) || toInt(a.amount) - toInt(b.amount));
}

/** "2026-12-12" plus days, for the default "valid until" of an offer. */
export function dateInDays(from: Date, days: number): string {
  const date = new Date(Date.UTC(from.getUTCFullYear(), from.getUTCMonth(), from.getUTCDate() + days));
  return date.toISOString().slice(0, 10);
}
