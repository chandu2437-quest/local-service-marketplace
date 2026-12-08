import { describe, expect, it } from "vitest";
import {
  addOnsFromParams,
  compareSelection,
  defaultScopeValues,
  formatDistance,
  maxPriceFromParam,
  quoteReference,
  scopeQuery,
  scopeValuesFromParams,
  sortFromParam,
  validFor,
} from "./discovery";
import type { InputField } from "./price-rules";

const cleaning: InputField[] = [
  { key: "bedrooms", label: "Bedrooms", type: "integer", required: true, min: 0, max: 10 },
  { key: "bathrooms", label: "Bathrooms", type: "integer", required: true, min: 1, max: 10 },
  { key: "cleaningType", label: "Type of clean", type: "choice", required: true, options: [{ value: "standard", label: "Standard" }, { value: "deep", label: "Deep clean" }] },
  { key: "pets", label: "Pets at home", type: "boolean", required: false },
  { key: "notes", label: "Notes", type: "text", required: false },
  { key: "extraRooms", label: "Extra rooms", type: "integer", required: false },
];

describe("defaultScopeValues", () => {
  it("starts from the smallest sensible answers so totals can be shown at once", () => {
    expect(defaultScopeValues(cleaning)).toEqual({ "input.bedrooms": "1", "input.bathrooms": "1", "input.cleaningType": "standard" });
  });

  it("respects a minimum above one and a maximum below it", () => {
    expect(defaultScopeValues([{ key: "hours", label: "Hours", type: "decimal", required: true, min: 2 }])).toEqual({ "input.hours": "2" });
    expect(defaultScopeValues([{ key: "floors", label: "Floors", type: "integer", required: true, min: 0, max: 0 }])).toEqual({ "input.floors": "0" });
  });
});

describe("scopeValuesFromParams", () => {
  it("uses the defaults when the address has no answers", () => {
    expect(scopeValuesFromParams(cleaning, { type: "individual" })).toEqual(defaultScopeValues(cleaning));
  });

  it("uses exactly what the address says once it has any answer", () => {
    expect(scopeValuesFromParams(cleaning, { "input.bedrooms": "3", "input.pets": "on", "input.cleaningType": ["deep", "standard"], other: "x" })).toEqual({
      "input.bedrooms": "3",
      "input.pets": "on",
      "input.cleaningType": "deep",
    });
  });
});

describe("page address helpers", () => {
  it("keeps only add-ons the service has", () => {
    expect(addOnsFromParams({ addOn: ["oven", "pool"] }, ["oven", "fridge"])).toEqual(["oven"]);
    expect(addOnsFromParams({}, ["oven"])).toEqual([]);
  });

  it("reads the comparison picks without duplicates or junk", () => {
    const a = "00000000-0000-4000-b000-000000000001";
    const b = "00000000-0000-4000-b000-000000000002";
    expect(compareSelection({ s: [a, b, a, "nope"] })).toEqual([a, b]);
    expect(compareSelection({ s: a })).toEqual([a]);
    expect(compareSelection({})).toEqual([]);
  });

  it("carries answers and extras in a query string", () => {
    expect(scopeQuery({ "input.bedrooms": "2", "input.notes": "" }, { s: ["a", "b"], sort: "distance", max: undefined })).toBe(
      "input.bedrooms=2&s=a&s=b&sort=distance",
    );
  });

  it("reads the sort order and the highest price", () => {
    expect(sortFromParam("distance")).toBe("Distance");
    expect(sortFromParam("anything")).toBe("Price");
    expect(maxPriceFromParam("")).toBeUndefined();
    expect(maxPriceFromParam("$120")).toBe(12000);
    expect(maxPriceFromParam("cheap")).toBeNull();
  });
});

describe("display helpers", () => {
  it("shows distances in miles", () => {
    expect(formatDistance(50)).toBe("Less than 0.1 mi away");
    expect(formatDistance(3700)).toBe("2.3 mi away");
    expect(formatDistance(32187)).toBe("20 mi away");
  });

  it("makes a short quote reference", () => {
    expect(quoteReference("019ae2c1-7b3a-7d55-9c1e-4f2a9b6c1d0e")).toBe("9B6C1D0E");
  });

  it("says how long a price still holds", () => {
    const now = new Date("2026-12-01T10:00:00Z");
    expect(validFor("2026-12-01T10:00:30Z", now)).toBe("less than a minute");
    expect(validFor("2026-12-01T10:01:10Z", now)).toBe("1 minute");
    expect(validFor("2026-12-01T10:59:00Z", now)).toBe("59 minutes");
    expect(validFor("2026-12-01T11:00:00Z", now)).toBe("1 hour");
    expect(validFor("2026-12-01T12:30:00Z", now)).toBe("2 hours 30 min");
  });
});

describe("outside listings", () => {
  it("formats a rating with its count, and leaves out what the source did not give", async () => {
    const { formatOutsideRating } = await import("./discovery");
    expect(formatOutsideRating(4.5, 120)).toBe("4.5 out of 5 (120 ratings)");
    expect(formatOutsideRating("4", 1)).toBe("4.0 out of 5 (1 rating)");
    expect(formatOutsideRating(3.75, null)).toBe("3.8 out of 5");
    expect(formatOutsideRating(4.2, 1234)).toBe("4.2 out of 5 (1,234 ratings)");
    expect(formatOutsideRating(null, 10)).toBeNull();
    expect(formatOutsideRating(9, 10)).toBeNull();
  });

  it("makes a phone number dialable only when it has enough digits", async () => {
    const { phoneHref } = await import("./discovery");
    expect(phoneHref("(972) 555-0142")).toBe("tel:9725550142");
    expect(phoneHref("+1 972-555-0142")).toBe("tel:+19725550142");
    expect(phoneHref("call us")).toBeNull();
    expect(phoneHref(null)).toBeNull();
  });
});
