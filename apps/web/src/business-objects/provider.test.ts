import { describe, expect, it } from "vitest";
import { formatDuration, formatServiceArea, moderationIntents, onboardingStepHref, providerCountLabel, providerStatusExplanation, radiusKm } from "./provider";
import { timeZoneOptions } from "./time-zones";

describe("provider view helpers", () => {
  it("explains each status in plain language", () => {
    expect(providerStatusExplanation("PendingReview")).toContain("We are reviewing your business");
    expect(providerStatusExplanation("Draft")).toContain("not visible to customers yet");
    expect(providerStatusExplanation("Draft", "Rejected")).toContain("not approved");
    expect(providerStatusExplanation("Active")).toContain("live");
    expect(providerStatusExplanation("Suspended")).toContain("suspended");
  });

  it("links each onboarding step to its page", () => {
    expect(onboardingStepHref("p1", "profile")).toBe("/business/p1/profile");
    expect(onboardingStepHref("p1", "serviceArea")).toBe("/business/p1/service-area");
    expect(onboardingStepHref("p1", "verification")).toBe("/business/p1/verification");
    expect(onboardingStepHref("p1", "services")).toBe("/business/p1/services");
    expect(onboardingStepHref("p1", "somethingNew")).toBe("/business/p1");
  });

  it("describes a service area", () => {
    const area = { city: "Irving", region: "TX", postalCode: "75039", countryCode: "US", serviceRadiusMeters: 20000 };
    expect(radiusKm(area)).toBe(20);
    expect(formatServiceArea(area)).toBe("Irving, TX and up to 20 km around");
  });

  it("labels category inventory", () => {
    expect(providerCountLabel(0)).toBe("Providers joining soon");
    expect(providerCountLabel(1)).toBe("1 provider");
    expect(providerCountLabel("3")).toBe("3 providers");
  });

  it("formats durations", () => {
    expect(formatDuration(45)).toBe("45 min");
    expect(formatDuration(120)).toBe("2 hr");
    expect(formatDuration("150")).toBe("2 hr 30 min");
  });

  it("offers only the moderation actions that fit the status", () => {
    expect(moderationIntents("PendingReview")).toEqual(["approve", "reject"]);
    expect(moderationIntents("Active")).toEqual(["suspend"]);
    expect(moderationIntents("Suspended")).toEqual(["reinstate"]);
    expect(moderationIntents("Draft")).toEqual([]);
  });

  it("keeps a saved time zone that is not in the short list", () => {
    expect(timeZoneOptions("America/Chicago").filter((option) => option.value === "America/Chicago")).toHaveLength(1);
    expect(timeZoneOptions("Europe/Paris").at(-1)).toEqual({ value: "Europe/Paris", label: "Europe/Paris" });
  });
});
