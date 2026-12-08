import { describe, expect, it } from "vitest";
import { categoryIcon, categoryTone } from "./category-visuals";

describe("categoryIcon", () => {
  it.each([
    ["residential-cleaning", "Cleaning", "sparkles"],
    ["mobile-car-detailing", "Car care", "car"],
    ["handyman", "Handyman", "wrench"],
    ["internet", "Internet", "wifi"],
    ["electricity", "Electricity", "bolt"],
    ["lawn-care", "Lawn care", "leaf"],
    ["moving", "Moving", "truck"],
    ["catering", "Catering", "utensils"],
    ["event-photography", "Photography", "camera"],
    ["home-inspection", "Home inspection", "home"],
  ])("%s -> %s", (slug, name, icon) => expect(categoryIcon(slug, name)).toBe(icon));

  it("falls back for a category nobody has seen before", () => expect(categoryIcon("pet-sitting", "Pet sitting")).toBe("sparkles"));
});

describe("categoryTone", () => {
  it("cycles through the palette so neighbours differ", () => {
    expect(categoryTone(0)).not.toBe(categoryTone(1));
    expect(categoryTone(5)).toBe(categoryTone(0));
  });
});
