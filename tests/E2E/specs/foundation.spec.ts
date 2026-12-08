import { expect, test } from "@playwright/test";
import { expectNoAccessibilityViolations, signInAs, submitSampleSignIn } from "./support";

test.describe("guest", () => {
  test("browses the home page without signing in", async ({ page }) => {
    await page.goto("/");
    await expect(page.getByRole("heading", { level: 1, name: "What do you need today?" })).toBeVisible();
    await expect(page).toHaveTitle("Scoutzo Services");
    await expect(page.getByRole("banner").getByRole("link", { name: "Scoutzo Services" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Cleaning" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Car care" })).toBeVisible();
    // Categories without inventory are labelled, not hidden.
    const handyman = page.getByRole("listitem").filter({ has: page.getByRole("heading", { name: "Handyman" }) });
    await expect(handyman.getByText("Coming soon")).toBeVisible();
    await expectNoAccessibilityViolations(page);
  });

  for (const path of ["/account", "/business", "/admin"]) {
    test(`is sent to sign in from ${path} and returned afterwards`, async ({ page }) => {
      await page.goto(path);
      await expect(page).toHaveURL(new RegExp(`/sign-in\\?next=${encodeURIComponent(path)}`));
      await expect(page.getByRole("heading", { level: 1, name: "Sign in" })).toBeVisible();
      await submitSampleSignIn(page, /Casey Consumer/);
      await expect(page).toHaveURL(path);
    });
  }

  test("sign-in page is accessible and ignores off-site return addresses", async ({ page }) => {
    await page.goto("/sign-in?next=https://evil.example/");
    await expect(page.getByRole("button", { name: /Casey Consumer/ })).toBeVisible();
    await expectNoAccessibilityViolations(page);
    await submitSampleSignIn(page, /Casey Consumer/);
    await expect(page).toHaveURL("/account");
  });

  test("unknown pages show a helpful not-found screen", async ({ page }) => {
    const response = await page.goto("/no-such-page");
    expect(response?.status()).toBe(404);
    await expect(page.getByRole("heading", { level: 1, name: "Page not found" })).toBeVisible();
  });
});

test.describe("roles", () => {
  test("a customer has an account but no business and no admin access", async ({ page }) => {
    await signInAs(page, /Casey Consumer/);
    await expect(page.getByText("You are not part of a business yet.")).toBeVisible();
    await expect(page.getByRole("link", { name: "Admin console" })).toHaveCount(0);

    await page.goto("/business");
    await expect(page.getByRole("heading", { name: "You don't have a business here yet" })).toBeVisible();

    await page.goto("/admin");
    await expect(page.getByRole("heading", { name: "You don't have access to the admin console" })).toBeVisible();
    await expect(page.getByRole("table")).toHaveCount(0);
  });

  test("a provider owner sees only their own business", async ({ page }) => {
    await signInAs(page, /Olivia Owner/, "/business");
    await expect(page.getByRole("heading", { name: "Sparkle & Shine Cleaning Co." })).toBeVisible();
    await expect(page.getByText("Your role: Owner")).toBeVisible();
    // Role queries ignore pages Next.js keeps mounted but hidden for back navigation.
    await expect(page.getByRole("heading", { name: "Lone Star Mobile Detailing" })).toHaveCount(0);
    await expect(page.getByRole("heading", { name: "Maria's Home Cleaning" })).toHaveCount(0);
    await expect(page.getByRole("listitem").filter({ has: page.getByRole("heading", { level: 2 }) })).toHaveCount(1);
    await expectNoAccessibilityViolations(page);
  });

  test("staff see their employer with the staff role", async ({ page }) => {
    await signInAs(page, /Stefan Staff/, "/business");
    await expect(page.getByText("Your role: Staff")).toBeVisible();
  });

  test("an administrator finds any provider in the admin console", async ({ page }) => {
    await signInAs(page, /Avery Admin/, "/admin");
    await expect(page.getByRole("heading", { name: "All providers" })).toBeVisible();
    await expectNoAccessibilityViolations(page);
    // Search by name: the list shows the newest providers first and tests keep adding more.
    for (const name of ["Sparkle & Shine Cleaning Co.", "Lone Star Mobile Detailing", "Maria's Home Cleaning"]) {
      await page.getByRole("searchbox", { name: "Find a provider" }).fill(name.slice(0, 9));
      await page.getByRole("button", { name: "Search" }).click();
      await expect(page.getByRole("table").getByRole("rowheader", { name })).toBeVisible();
    }
  });

  test("signing out ends the session", async ({ page }) => {
    await signInAs(page, /Casey Consumer/);
    await page.getByRole("button", { name: "Sign out" }).click();
    await expect(page).toHaveURL("/");
    await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible();
    await page.goto("/account");
    await expect(page).toHaveURL(/\/sign-in/);
  });

  test("the session cookie is httpOnly and unreadable by page scripts", async ({ page, context }) => {
    await signInAs(page, /Casey Consumer/);
    const cookie = (await context.cookies()).find((c) => c.name.includes("marketplace_session"));
    expect(cookie?.httpOnly).toBe(true);
    expect(cookie?.sameSite).toBe("Lax");
    expect(await page.evaluate(() => document.cookie)).not.toContain("marketplace_session");
  });
});

test.describe("layout and keyboard", () => {
  test("keyboard users can skip to the main content", async ({ page }) => {
    await page.goto("/");
    await page.keyboard.press("Tab");
    await expect(page.getByRole("link", { name: "Skip to main content" })).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(page.locator("#main")).toBeFocused();
  });

  test("navigation adapts to the screen size without horizontal scrolling", async ({ page, isMobile }) => {
    await page.goto("/");
    const primaryNav = page.getByRole("navigation", { name: "Primary" });
    if (isMobile) {
      await expect(primaryNav).toBeVisible();
      await expect(primaryNav.getByRole("link", { name: "Home" })).toHaveAttribute("aria-current", "page");
      await primaryNav.getByRole("link", { name: "Business" }).click();
      await expect(page).toHaveURL(/\/sign-in/);
    } else {
      await expect(primaryNav).toBeHidden();
      await expect(page.getByRole("link", { name: "List your business" }).first()).toBeVisible();
    }
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow).toBeLessThanOrEqual(0);
  });
});
