import { describe, expect, it } from "vitest";
import { safeNextPath } from "./navigation";

describe("safeNextPath", () => {
  it("keeps same-site paths, including the query string", () => {
    expect(safeNextPath("/business")).toBe("/business");
    expect(safeNextPath("/admin?tab=providers")).toBe("/admin?tab=providers");
    expect(safeNextPath(["/account", "/other"])).toBe("/account");
  });

  it.each([
    undefined,
    "",
    "https://evil.example/phish",
    "//evil.example",
    "/\\evil.example",
    "javascript:alert(1)",
    "business",
  ])("falls back for unsafe value %s", (value) => {
    expect(safeNextPath(value)).toBe("/account");
    expect(safeNextPath(value, "/")).toBe("/");
  });
});
