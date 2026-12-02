import { describe, expect, it } from "vitest";
import {
  addDays,
  bookingStatusLabel,
  formatDay,
  formatTime,
  formatWhen,
  hoursFromForm,
  isCalendarDate,
  minutesLeft,
  minutesToTime,
  paymentSentence,
  timeToMinutes,
  timeZoneLabel,
  zonedToUtc,
} from "./booking";

const chicago = "America/Chicago";

describe("dates and times", () => {
  it("shows an instant in the provider's time zone", () => {
    expect(formatWhen("2026-12-07T15:30:00Z", chicago)).toBe("Mon, Dec 7, 9:30 AM");
    expect(formatTime("2026-12-07T21:00:00Z", chicago)).toBe("3:00 PM");
    expect(formatDay("2026-12-07")).toBe("Monday, December 7");
    expect(timeZoneLabel(chicago, new Date("2026-12-07T15:30:00Z"))).toBe("Central Time");
  });

  it("moves calendar dates without drifting", () => {
    expect(addDays("2026-12-30", 3)).toBe("2027-01-02");
    expect(addDays("2026-03-08", -7)).toBe("2026-03-01");
    expect(isCalendarDate("2026-12-07")).toBe(true);
    expect(isCalendarDate("2026-13-40")).toBe(false);
    expect(isCalendarDate("tomorrow")).toBe(false);
  });

  it("converts between minutes and time inputs", () => {
    expect(minutesToTime(570)).toBe("09:30");
    expect(minutesToTime(1440)).toBe("23:59");
    expect(timeToMinutes("09:30")).toBe(570);
    expect(timeToMinutes("23:59", true)).toBe(1440);
    expect(timeToMinutes("23:59")).toBe(1439);
    expect(timeToMinutes("24:00")).toBeNull();
    expect(timeToMinutes("soon")).toBeNull();
  });

  it("finds the instant a wall clock in a time zone shows", () => {
    expect(zonedToUtc("2026-12-07", "09:30", chicago)).toBe("2026-12-07T15:30:00.000Z"); // winter, UTC-6
    expect(zonedToUtc("2026-07-07", "09:30", chicago)).toBe("2026-07-07T14:30:00.000Z"); // summer, UTC-5
    expect(zonedToUtc("2026-03-08", "08:00", chicago)).toBe("2026-03-08T13:00:00.000Z"); // the day clocks go forward
    expect(zonedToUtc("2026-12-07", "09:30", "UTC")).toBe("2026-12-07T09:30:00.000Z");
    expect(zonedToUtc("nope", "09:30", chicago)).toBeNull();
  });

  it("counts the minutes left, never below zero", () => {
    const now = new Date("2026-12-07T10:00:00Z");
    expect(minutesLeft("2026-12-07T10:09:10Z", now)).toBe(10);
    expect(minutesLeft("2026-12-07T09:00:00Z", now)).toBe(0);
  });
});

describe("hoursFromForm", () => {
  it("reads one time range per ticked day", () => {
    const { windows, errors } = hoursFromForm({
      "open.Monday": "on",
      "start.Monday": "08:00",
      "end.Monday": "18:00",
      "start.Tuesday": "08:00", // not ticked, so ignored
      "end.Tuesday": "18:00",
      "open.Sunday": "on",
      "start.Sunday": "00:00",
      "end.Sunday": "23:59",
    });
    expect(errors).toEqual({});
    expect(windows).toEqual([
      { day: "Monday", startMinute: 480, endMinute: 1080 },
      { day: "Sunday", startMinute: 0, endMinute: 1440 },
    ]);
  });

  it("explains times that are missing or the wrong way round", () => {
    const { windows, errors } = hoursFromForm({ "open.Monday": "on", "start.Monday": "18:00", "end.Monday": "08:00", "open.Friday": "on" });
    expect(windows).toEqual([]);
    expect(errors).toEqual({
      "end.Monday": ["Must be after the start time."],
      "start.Friday": ["Enter a start time."],
      "end.Friday": ["Enter an end time."],
    });
  });
});

describe("booking words", () => {
  it("names each status", () => {
    expect(bookingStatusLabel("PaymentPending")).toBe("Waiting for payment");
    expect(bookingStatusLabel("InProgress")).toBe("In progress");
  });

  it("says what happened to the money", () => {
    expect(paymentSentence({ paymentStatus: "Paid", refundedAmount: 0, status: "Confirmed" })).toBe("Paid.");
    expect(paymentSentence({ paymentStatus: "Paid", refundedAmount: 0, status: "Cancelled" })).toBe("Paid. This cancellation was too late for a refund.");
    expect(paymentSentence({ paymentStatus: "Refunded", refundedAmount: 10000, status: "Cancelled" })).toBe("Refunded in full.");
    expect(paymentSentence({ paymentStatus: "Pending", refundedAmount: 0, status: "Expired" })).toBe("Never paid.");
    expect(paymentSentence({ paymentStatus: null, refundedAmount: 0, status: "Expired" })).toBeNull();
  });
});
