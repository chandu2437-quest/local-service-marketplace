import { describe, expect, it } from "vitest";
import { groupCategories, type Category } from "./catalog";
import { isPlatformStaff, isProviderMember, roleLabel, type CurrentUser } from "./user";

const user = (overrides: Partial<CurrentUser> = {}): CurrentUser => ({
  id: "1",
  email: "casey@sandbox.example",
  displayName: "Casey",
  platformRole: "None",
  hasMfa: false,
  memberships: [],
  ...overrides,
});

describe("roles", () => {
  it("treats only admin and support as platform staff", () => {
    expect(isPlatformStaff(null)).toBe(false);
    expect(isPlatformStaff(user())).toBe(false);
    expect(isPlatformStaff(user({ platformRole: "Support" }))).toBe(true);
    expect(isPlatformStaff(user({ platformRole: "Admin" }))).toBe(true);
  });

  it("knows whether someone belongs to a business", () => {
    expect(isProviderMember(user())).toBe(false);
    expect(isProviderMember(user({ memberships: [{ providerId: "p", role: "Staff" }] }))).toBe(true);
  });

  it("labels every role in plain language", () => {
    expect(roleLabel("None")).toBe("Customer");
    expect(roleLabel("Owner")).toBe("Owner");
    expect(roleLabel("Admin")).toBe("Administrator");
  });
});

describe("groupCategories", () => {
  const category = (slug: string, status: Category["status"]) => ({ slug, status }) as Category;

  it("separates bookable from coming-soon categories and drops hidden ones", () => {
    const grouped = groupCategories([
      category("internet", "ComingSoon"),
      category("cleaning", "Active"),
      category("secret", "Hidden"),
      category("car-care", "Active"),
    ]);
    expect(grouped.available.map((c) => c.slug)).toEqual(["cleaning", "car-care"]);
    expect(grouped.comingSoon.map((c) => c.slug)).toEqual(["internet"]);
  });
});
