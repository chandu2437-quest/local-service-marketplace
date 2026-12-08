import type { components } from "@/data-objects/api";
import { parseMoney, toInt } from "./money";
import { fieldKind, type FormValues, type InputField } from "./price-rules";
import { previewInput } from "./scope-inputs";

export type ServiceOffer = components["schemas"]["ServiceOfferResponse"];
export type ServiceSearch = components["schemas"]["ServiceSearchResponse"];
export type ServiceComparison = components["schemas"]["ServiceComparisonResponse"];
export type Quote = components["schemas"]["QuoteResponse"];
export type Place = components["schemas"]["PlaceResponse"];

/** Query parameters as Next.js hands them to a page. */
export type PageParams = Record<string, string | string[] | undefined>;

export const first = (value: string | string[] | undefined): string => (Array.isArray(value) ? (value[0] ?? "") : (value ?? ""));
const all = (value: string | string[] | undefined): string[] => (value === undefined ? [] : Array.isArray(value) ? value : [value]);

/** Query parameter names shared by the results, comparison and price pages. */
export const discoveryParam = { service: "s", providerType: "type", maxPrice: "max", sort: "sort", nearby: "nearby", cursor: "cursor" };

/** The most services the comparison shows side by side. The API enforces its own limit. */
export const maxCompare = 3;

/**
 * Answers to start from, so a results page can show totals straight away: the smallest
 * sensible number (at least 1 where allowed) and the first choice of each required question.
 */
export function defaultScopeValues(fields: InputField[] | null | undefined): FormValues {
  const values: FormValues = {};
  for (const field of fields ?? []) {
    if (!field.key) continue;
    const name = previewInput.field(field.key);
    switch (fieldKind(field)) {
      case "number": {
        if (!field.required) break;
        const min = field.min === null || field.min === undefined ? 1 : Number(field.min);
        const max = field.max === null || field.max === undefined ? Number.POSITIVE_INFINITY : Number(field.max);
        values[name] = String(Math.min(Math.max(min, 1), max));
        break;
      }
      case "choice":
        if (field.required) values[name] = field.options?.[0]?.value ?? "";
        break;
      default:
        break; // unticked boxes and empty text are their own defaults
    }
  }
  return values;
}

/**
 * The answers in a page address. When the address carries none of this service's
 * questions, the defaults apply; otherwise exactly what the address says (a missing
 * checkbox means "no").
 */
export function scopeValuesFromParams(fields: InputField[] | null | undefined, params: PageParams): FormValues {
  const names = (fields ?? []).filter((field) => field.key).map((field) => previewInput.field(field.key!));
  if (!names.some((name) => params[name] !== undefined)) return defaultScopeValues(fields);
  const values: FormValues = {};
  for (const name of names) {
    const value = first(params[name]).trim().slice(0, 1000);
    if (value !== "") values[name] = value;
  }
  return values;
}

/** Add-on keys ticked in a page address. */
export function addOnsFromParams(params: PageParams, known: string[]): string[] {
  const chosen = new Set(all(params[previewInput.addOn]));
  return known.filter((key) => chosen.has(key));
}

/** Service ids picked for comparison, without duplicates, in the order picked. */
export function compareSelection(params: PageParams): string[] {
  return [...new Set(all(params[discoveryParam.service]).filter((id) => /^[0-9a-f-]{36}$/i.test(id)))];
}

/** Builds the query string that carries answers (and anything else) to another page. */
export function scopeQuery(values: FormValues, extra: Record<string, string | string[] | undefined> = {}): string {
  const query = new URLSearchParams();
  for (const [name, value] of Object.entries(values)) if (value !== "") query.set(name, value);
  for (const [name, value] of Object.entries(extra)) for (const item of all(value)) if (item !== "") query.append(name, item);
  return query.toString();
}

export type SortOrder = "Price" | "Distance";

export function sortFromParam(value: string): SortOrder {
  return value === "distance" ? "Distance" : "Price";
}

/** A typed highest price in dollars as minor units; undefined when blank; null when unreadable. */
export function maxPriceFromParam(text: string): number | undefined | null {
  if (text.trim() === "") return undefined;
  const parsed = parseMoney(text);
  return parsed.ok ? parsed.amount : null;
}

/** "2.3 mi away"; the pilot is in the United States, so distances are in miles. */
export function formatDistance(meters: number | string): string {
  const miles = toInt(meters) / 1609.344;
  if (miles < 0.1) return "Less than 0.1 mi away";
  return `${miles < 10 ? miles.toFixed(1) : Math.round(miles)} mi away`;
}

/** "Irving, TX 75038". */
export function formatPlace(place: Place): string {
  return `${place.city}, ${place.region} ${place.postalCode}`;
}

/** A short reference people can read out: the last eight characters of the quote id. */
export function quoteReference(id: string): string {
  return id.replace(/-/g, "").slice(-8).toUpperCase();
}

/** How long a quoted price still holds, in words. */
export function validFor(expiresAtUtc: string, now: Date): string {
  const minutes = Math.floor((new Date(expiresAtUtc).getTime() - now.getTime()) / 60_000);
  if (minutes < 1) return "less than a minute";
  if (minutes < 60) return minutes === 1 ? "1 minute" : `${minutes} minutes`;
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  const hourText = hours === 1 ? "1 hour" : `${hours} hours`;
  return rest === 0 ? hourText : `${hourText} ${rest} min`;
}

/** What a results count says: "3 providers", "1 provider". */
export function offerCountLabel(count: number | string): string {
  const total = toInt(count);
  return total === 1 ? "1 provider" : `${total} providers`;
}

/** "4.5 out of 5 (120 ratings)"; null when the source gave no rating. */
export function formatOutsideRating(rating: number | string | null | undefined, count: number | string | null | undefined): string | null {
  if (rating === null || rating === undefined || rating === "") return null;
  const value = Number(rating);
  if (!Number.isFinite(value) || value < 0 || value > 5) return null;
  const total = count === null || count === undefined || count === "" ? NaN : Number(count);
  const counted = Number.isInteger(total) && total >= 0 ? ` (${total.toLocaleString("en-US")} ${total === 1 ? "rating" : "ratings"})` : "";
  return `${value.toFixed(1)} out of 5${counted}`;
}

/** A tel: address for a displayed phone number; null when it has too few digits to dial. */
export function phoneHref(phone: string | null | undefined): string | null {
  const digits = (phone ?? "").replace(/[^\d+]/g, "");
  return digits.replace(/\D/g, "").length >= 7 ? `tel:${digits}` : null;
}
