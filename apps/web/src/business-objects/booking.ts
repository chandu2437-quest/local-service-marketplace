import type { components } from "@/data-objects/api";
import { toInt } from "./money";

export type Booking = components["schemas"]["BookingResponse"];
export type BookingStatus = components["schemas"]["BookingStatus"];
export type ServiceAvailability = components["schemas"]["ServiceAvailabilityResponse"];
export type ProviderCalendar = components["schemas"]["ProviderCalendarResponse"];
export type WorkingWindow = components["schemas"]["WorkingWindowDto"];
export type DayOfWeek = components["schemas"]["DayOfWeek"];

export const weekDays: DayOfWeek[] = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

/** "Mon, Dec 7, 9:30 AM" in the given time zone. */
export function formatWhen(utc: string, timeZone: string): string {
  return new Intl.DateTimeFormat("en-US", { timeZone, weekday: "short", month: "short", day: "numeric", hour: "numeric", minute: "2-digit" }).format(
    new Date(utc),
  );
}

/** "9:30 AM" in the given time zone. */
export function formatTime(utc: string, timeZone: string): string {
  return new Intl.DateTimeFormat("en-US", { timeZone, hour: "numeric", minute: "2-digit" }).format(new Date(utc));
}

/** "Monday, December 7" for a calendar date (yyyy-mm-dd), which has no time zone of its own. */
export function formatDay(date: string): string {
  return new Intl.DateTimeFormat("en-US", { timeZone: "UTC", weekday: "long", month: "long", day: "numeric" }).format(new Date(`${date}T00:00:00Z`));
}

/** A short name for a time zone, for example "Central Time" for America/Chicago. */
export function timeZoneLabel(timeZone: string, at: Date = new Date()): string {
  const part = new Intl.DateTimeFormat("en-US", { timeZone, timeZoneName: "longGeneric" }).formatToParts(at).find((p) => p.type === "timeZoneName");
  return part?.value ?? timeZone;
}

/** Adds days to a calendar date (yyyy-mm-dd). */
export function addDays(date: string, days: number): string {
  const value = new Date(`${date}T00:00:00Z`);
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
}

export const isCalendarDate = (value: string): boolean => /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(`${value}T00:00:00Z`));

/** Minutes from midnight to the "HH:MM" a time input uses; 1440 (end of day) is shown as 23:59. */
export function minutesToTime(minutes: number | string): string {
  const total = Math.min(toInt(minutes), 24 * 60 - 1);
  return `${String(Math.floor(total / 60)).padStart(2, "0")}:${String(total % 60).padStart(2, "0")}`;
}

/** "HH:MM" to minutes from midnight, or null when it is not a time. An end of 23:59 means the end of the day. */
export function timeToMinutes(time: string, isEnd = false): number | null {
  const match = /^(\d{1,2}):(\d{2})$/.exec(time.trim());
  if (!match) return null;
  const [hours, minutes] = [Number(match[1]), Number(match[2])];
  if (hours > 23 || minutes > 59) return null;
  const total = hours * 60 + minutes;
  return isEnd && total === 24 * 60 - 1 ? 24 * 60 : total;
}

/** Input names of the working-hours form. */
export const hoursInput = {
  open: (day: DayOfWeek) => `open.${day}`,
  start: (day: DayOfWeek) => `start.${day}`,
  end: (day: DayOfWeek) => `end.${day}`,
  buffer: "travelBufferMinutes",
};

/** Reads the working-hours form: one time range per ticked day. */
export function hoursFromForm(values: Record<string, string>): { windows: WorkingWindow[]; errors: Record<string, string[]> } {
  const windows: WorkingWindow[] = [];
  const errors: Record<string, string[]> = {};
  for (const day of weekDays) {
    if (!values[hoursInput.open(day)]) continue;
    const start = timeToMinutes(values[hoursInput.start(day)] ?? "");
    const end = timeToMinutes(values[hoursInput.end(day)] ?? "", true);
    if (start === null) errors[hoursInput.start(day)] = ["Enter a start time."];
    if (end === null) errors[hoursInput.end(day)] = ["Enter an end time."];
    if (start !== null && end !== null) {
      if (end <= start) errors[hoursInput.end(day)] = ["Must be after the start time."];
      else windows.push({ day, startMinute: start, endMinute: end });
    }
  }
  return { windows, errors };
}

/**
 * The instant (UTC, ISO) at which a wall clock in a time zone shows the given date and time.
 * Returns null for input that is not a date and time.
 */
export function zonedToUtc(date: string, time: string, timeZone: string): string | null {
  const minutes = timeToMinutes(time);
  if (!isCalendarDate(date) || minutes === null) return null;
  const asIfUtc = Date.parse(`${date}T00:00:00Z`) + minutes * 60_000;
  // Ask what the zone's clock shows at that instant, and shift by the difference. Twice, so
  // times next to a clock change settle on the right side.
  let guess = asIfUtc;
  for (let i = 0; i < 2; i++) guess = asIfUtc - (wallClockAsUtc(guess, timeZone) - guess);
  return new Date(guess).toISOString();
}

function wallClockAsUtc(instant: number, timeZone: string): number {
  const parts = new Intl.DateTimeFormat("en-US", {
    timeZone,
    hourCycle: "h23",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  }).formatToParts(new Date(instant));
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value);
  return Date.UTC(get("year"), get("month") - 1, get("day"), get("hour"), get("minute"), get("second"));
}

const statusWords: Record<BookingStatus, string> = {
  PaymentPending: "Waiting for payment",
  Confirmed: "Confirmed",
  InProgress: "In progress",
  Completed: "Completed",
  Expired: "Expired",
  Cancelled: "Cancelled",
};

export const bookingStatusLabel = (status: BookingStatus): string => statusWords[status];

export function bookingStatusTone(status: BookingStatus): "neutral" | "positive" | "attention" | "critical" {
  switch (status) {
    case "Confirmed":
    case "InProgress":
    case "Completed":
      return "positive";
    case "PaymentPending":
      return "attention";
    case "Cancelled":
      return "critical";
    default:
      return "neutral";
  }
}

/** What happens to the money, in a sentence, for a booking that is closed or being cancelled. */
export function paymentSentence(booking: Pick<Booking, "paymentStatus" | "refundedAmount" | "status">): string | null {
  switch (booking.paymentStatus) {
    case "Paid":
      return booking.status === "Cancelled" ? "Paid. This cancellation was too late for a refund." : "Paid.";
    case "Refunded":
      return "Refunded in full.";
    case "PartiallyRefunded":
      return "Partly refunded.";
    case "Failed":
      return "The last payment attempt was declined.";
    case "Pending":
      return booking.status === "PaymentPending" ? "Not paid yet." : "Never paid.";
    default:
      return null;
  }
}

/** Minutes left until an instant, never below zero. */
export function minutesLeft(utc: string, now: Date): number {
  return Math.max(0, Math.ceil((new Date(utc).getTime() - now.getTime()) / 60_000));
}
