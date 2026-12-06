import { describe, expect, it } from "vitest";
import { dateInDays, formatBudget, formatDate, requestExplanation, requestStatusLabel, sortOffers, type RequestOffer } from "@/business-objects/request";

describe("request wording", () => {
  it("describes a budget only as far as it was given", () => {
    expect(formatBudget(10000, 15000, "USD")).toBe("$100.00 to $150.00");
    expect(formatBudget(null, 15000, "USD")).toBe("up to $150.00");
    expect(formatBudget("10000", null, "USD")).toBe("from $100.00");
    expect(formatBudget(12000, 12000, "USD")).toBe("$120.00");
    expect(formatBudget(null, null, "USD")).toBeNull();
  });

  it("names a calendar date without moving it to another day", () => {
    expect(formatDate("2026-12-12")).toBe("Saturday, December 12");
    expect(dateInDays(new Date("2026-12-28T23:30:00Z"), 7)).toBe("2027-01-04");
  });

  it("says how many providers were asked and what to do next", () => {
    expect(requestExplanation({ status: "Matched", invitedProviders: 1 })).toContain("We asked 1 provider near you");
    expect(requestExplanation({ status: "Matched", invitedProviders: 3 })).toContain("3 providers");
    expect(requestExplanation({ status: "Accepted", invitedProviders: 3 })).toContain("nothing is booked");
    expect(requestStatusLabel("OffersReceived")).toBe("Offers received");
  });

  it("orders offers: the accepted one, then open ones by price, then the rest", () => {
    const offer = (id: string, status: RequestOffer["status"], amount: number) => ({ id, status, amount }) as RequestOffer;
    const sorted = sortOffers([offer("declined", "Declined", 100), offer("dear", "Sent", 20000), offer("accepted", "Accepted", 30000), offer("cheap", "Sent", 9000)]);
    expect(sorted.map((o) => o.id)).toEqual(["accepted", "cheap", "dear", "declined"]);
  });
});
