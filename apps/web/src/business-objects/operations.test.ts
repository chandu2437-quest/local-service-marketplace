import { describe, expect, it } from "vitest";
import {
  attentionKinds,
  auditActionLabel,
  auditFacts,
  caseKindLabel,
  caseOutcomeLabel,
  caseStatusLabel,
  caseStatusTone,
  formatDateTime,
  refundNeedsSecondAdmin,
} from "./operations";

describe("support cases", () => {
  it("names kinds, statuses and outcomes in plain words", () => {
    expect(caseKindLabel("NoShow")).toBe("Nobody turned up");
    expect(caseStatusLabel("Open")).toBe("Waiting for support");
    expect(caseStatusTone("Open")).toBe("attention");
    expect(caseStatusTone("Resolved")).toBe("positive");
    expect(caseOutcomeLabel("Refunded")).toBe("Money was refunded");
  });
});

describe("staff views", () => {
  it("lists the reasons a booking needs attention, without 'None'", () => {
    expect(attentionKinds).toEqual(["AwaitingPayment", "NotStarted", "NotCompleted", "RecentlyCancelled"]);
  });

  it("asks for a second admin at or above the threshold", () => {
    expect(refundNeedsSecondAdmin(19_999, 20_000)).toBe(false);
    expect(refundNeedsSecondAdmin(20_000, 20_000)).toBe(true);
    expect(refundNeedsSecondAdmin(1, 0)).toBe(true);
  });

  it("shows times in the pilot region's zone", () => {
    expect(formatDateTime("2026-12-07T18:30:00Z")).toBe("Dec 7, 2026, 12:30 PM");
    expect(formatDateTime(null)).toBe("");
  });
});

describe("audit log", () => {
  it("names known actions and shows unknown ones as recorded", () => {
    expect(auditActionLabel("refund.issued")).toBe("Refund issued");
    expect(auditActionLabel("something.new")).toBe("something.new");
  });

  it("reads the extra facts of an entry, skipping empty ones", () => {
    expect(auditFacts('{"amount":2500,"currency":"USD","caseId":null,"by":"Staff"}')).toEqual([
      { name: "amount", value: "2500" },
      { name: "currency", value: "USD" },
      { name: "by", value: "Staff" },
    ]);
    expect(auditFacts(null)).toEqual([]);
    expect(auditFacts("not json")).toEqual([]);
    expect(auditFacts("[1,2]")).toEqual([]);
  });
});
