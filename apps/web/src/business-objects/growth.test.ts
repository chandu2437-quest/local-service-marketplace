import { describe, expect, it } from "vitest";
import { zonedToUtc } from "./booking";
import { dealStateLabel, endOfDayUtc, formatDayIn, formatMonth, ratingSentence, share, stars } from "./growth";

describe("reviews", () => {
  it("draws stars for a rating", () => {
    expect(stars(4)).toBe("★★★★☆");
    expect(stars("5")).toBe("★★★★★");
    expect(stars(0)).toBe("☆☆☆☆☆");
    expect(stars(9)).toBe("★★★★★");
  });

  it("says the average in words, and nothing without reviews", () => {
    expect(ratingSentence(4.5, 12)).toBe("4.5 out of 5 from 12 reviews");
    expect(ratingSentence(5, 1)).toBe("5.0 out of 5 from 1 review");
    expect(ratingSentence(null, 0)).toBeNull();
  });
});

describe("deals", () => {
  it("names the states", () => {
    expect(dealStateLabel("Live")).toBe("Running");
    expect(dealStateLabel("Scheduled")).toBe("Starts later");
  });

  it("runs a deal through its last day in the provider's time zone", () => {
    // Central Standard Time is UTC-6: the 21st ends at 06:00 UTC on the 22nd.
    expect(endOfDayUtc("2026-12-21", "America/Chicago", zonedToUtc)).toBe("2026-12-22T06:00:00.000Z");
    expect(endOfDayUtc("not-a-date", "America/Chicago", zonedToUtc)).toBeNull();
    expect(formatDayIn("2026-12-22T05:59:00Z", "America/Chicago")).toBe("Dec 21, 2026");
  });
});

describe("reports", () => {
  it("names months and works out shares", () => {
    expect(formatMonth("2026-12-01")).toBe("December 2026");
    expect(share(8, 2)).toBe("25%");
    expect(share(0, 0)).toBeNull();
  });
});
