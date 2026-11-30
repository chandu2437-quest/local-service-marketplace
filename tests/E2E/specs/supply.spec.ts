import { expect, test, type Browser, type Page } from "@playwright/test";
import { expectNoAccessibilityViolations as expectAccessible, signInAs } from "./support";

const password = "correct horse battery staple";
const unique = () => `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
/** Every checked screen must be accessible and must fit the viewport width (no sideways page scroll). */
async function expectNoAccessibilityViolations(page: Page) {
  await expectAccessible(page);
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow, "horizontal overflow in pixels").toBeLessThanOrEqual(0);
}

const sparkleId = "00000000-0000-4000-b000-000000000001";

/** A confirmation shown after saving. Role queries skip pages Next.js keeps mounted but hidden. */
const notice = (page: Page, text: string | RegExp) => page.getByRole("status").filter({ hasText: text });
const alertWith = (page: Page, text: string | RegExp) => page.getByRole("alert").filter({ hasText: text });
const heading = (page: Page, name: string | RegExp, level = 1) => page.getByRole("heading", { level, name });

async function registerNewAccount(page: Page, displayName = "Erin Example") {
  await page.goto("/register");
  await page.getByLabel("Your name").fill(displayName);
  await page.getByLabel("Email").fill(`e2e-${unique()}@test.example`);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Create account" }).click();
  await expect(page).toHaveURL("/account");
}

/** Registers a new owner and creates a business through the form. Leaves the page on its dashboard. */
async function createBusiness(page: Page) {
  const name = `E2E Clean ${unique()}`;
  await registerNewAccount(page);
  await page.goto("/business");
  await page.getByRole("link", { name: "Create a business" }).click();
  await expect(heading(page, "Create a business")).toBeVisible();
  await page.getByRole("radio", { name: /Organization/ }).check();
  await page.getByRole("textbox", { name: "Business name" }).fill(name);
  await expect(page.getByRole("combobox", { name: "Time zone" })).toHaveValue("America/Chicago");
  await page.getByRole("button", { name: "Create business" }).click();
  await expect(page).toHaveURL(/\/business\/[0-9a-f-]{36}\?notice=created$/);
  await expect(heading(page, name)).toBeVisible();
  const providerId = new URL(page.url()).pathname.split("/")[2];
  return { name, providerId, home: `/business/${providerId}` };
}

const step = (page: Page, title: string) => page.getByRole("listitem").filter({ has: page.getByRole("link", { name: title }) });

/** Fills in the three onboarding forms that are not about services. */
async function completeBusinessDetails(page: Page, home: string) {
  await step(page, "Describe your business").getByRole("link").click();
  await expect(heading(page, "Business profile")).toBeVisible();
  await page.getByRole("textbox", { name: "About your business" }).fill("A fictional cleaning business used by automated tests.");
  await page.getByRole("button", { name: "Save profile" }).click();
  await expect(notice(page, "Profile saved.")).toBeVisible();
  await expect(step(page, "Describe your business")).toContainText("Done");

  await step(page, "Set your service area").getByRole("link").click();
  await expect(heading(page, "Service area")).toBeVisible();
  await page.getByRole("textbox", { name: "ZIP code" }).fill("75062");
  await page.getByRole("textbox", { name: "How far you travel (km)" }).fill("10");
  await page.getByRole("button", { name: "Save service area" }).click();
  await expect(notice(page, "Service area saved.")).toBeVisible();

  await step(page, "Add verification details").getByRole("link").click();
  await expect(heading(page, "Verification details")).toBeVisible();
  await page.getByRole("textbox", { name: "Legal name" }).fill("E2E Clean LLC (fictional)");
  await page.getByRole("textbox", { name: "Licence number (optional)" }).fill("TX-000");
  await page.getByRole("button", { name: "Save verification details" }).click();
  await expect(notice(page, "Verification details saved.")).toBeVisible();
  await expect(page).toHaveURL(new RegExp(`${home}\\?`));
}

/** Adds a cleaning service with prices and an add-on, then publishes it. Returns the editor's address. */
async function addPublishedService(page: Page, home: string) {
  await page.goto(`${home}/services/new`);
  await page.getByRole("link", { name: "Cleaning" }).click();
  await expect(page.getByRole("textbox", { name: "Service name" })).toBeVisible();
  await page.getByRole("textbox", { name: "Service name" }).fill("Standard clean");
  await page.getByRole("textbox", { name: "Description", exact: true }).fill("Kitchens, bathrooms and floors.");
  await page.getByRole("textbox", { name: "Typical length (minutes)" }).fill("120");
  await page.getByRole("textbox", { name: "Base price ($)" }).fill("60");
  await page.getByRole("textbox", { name: "Price per bedrooms ($)" }).fill("10");
  await page.getByRole("textbox", { name: "Price per bathrooms ($)" }).fill("15.00");
  await page.getByRole("textbox", { name: "Type of clean: Deep clean ($)" }).fill("40");
  await page.getByRole("textbox", { name: "How often: Weekly ($)" }).fill("-5");
  await page.getByRole("button", { name: "Add an add-on" }).click();
  await page.getByRole("textbox", { name: "Add-on 1 name" }).fill("Inside windows");
  await page.getByRole("textbox", { name: "Add-on 1 price ($)" }).fill("30");
  await page.getByRole("button", { name: "Save service" }).click();
  await expect(page).toHaveURL(/\/services\/[0-9a-f-]{36}\?notice=created$/);
  await expect(notice(page, "Service saved as a draft.")).toBeVisible();
  const editor = new URL(page.url()).pathname;

  await page.getByRole("button", { name: "Publish", exact: true }).click();
  await expect(notice(page, "Service published.")).toBeVisible();
  return editor;
}

async function onboardAndSubmit(page: Page) {
  const business = await createBusiness(page);
  await completeBusinessDetails(page, business.home);
  await addPublishedService(page, business.home);
  await page.goto(business.home);
  await page.getByRole("button", { name: "Submit for review" }).click();
  await expect(notice(page, "Your business was sent for review.")).toBeVisible();
  return business;
}

/** Opens a provider from the admin console's review queue in a separate signed-in browser session. */
async function openInReviewQueue(browser: Browser, baseURL: string | undefined, who: RegExp, businessName: string) {
  const context = await browser.newContext({ baseURL });
  const page = await context.newPage();
  await signInAs(page, who, "/admin");
  const queue = page.getByRole("region", { name: "Waiting for review" });
  await queue.getByRole("link", { name: businessName }).click();
  await expect(heading(page, businessName)).toBeVisible();
  return { context, page };
}

test.describe("provider onboarding", () => {
  // Several forms and three sessions; the dev server also compiles each page on first use.
  test.setTimeout(180_000);

  test("a new business onboards, is approved by an administrator and appears publicly", async ({ page, browser, baseURL }) => {
    const { name, home } = await createBusiness(page);

    // A new business starts with every step open and cannot be submitted.
    for (const title of ["Describe your business", "Set your service area", "Add verification details", "Publish your first service"])
      await expect(step(page, title)).toContainText("Not done yet");
    await expect(page.getByRole("button", { name: "Submit for review" })).toBeDisabled();
    await expectNoAccessibilityViolations(page);

    await completeBusinessDetails(page, home);
    const editor = await addPublishedService(page, home);

    // What was typed in dollars comes back unchanged, and the "from" price is the server's.
    await expect(page.getByRole("textbox", { name: "Base price ($)" })).toHaveValue("60.00");
    await expect(page.getByRole("textbox", { name: "How often: Weekly ($)" })).toHaveValue("-5.00");
    await expect(page.getByRole("textbox", { name: "Add-on 1 name" })).toHaveValue("Inside windows");
    await expect(page.getByRole("main")).toContainText("Customers see: from $70.00");
    await expectNoAccessibilityViolations(page);

    await page.goto(`${home}/services`);
    const card = page.getByRole("listitem").filter({ has: heading(page, "Standard clean", 2) });
    await expect(card).toContainText("Published");
    await expect(card).toContainText("from $70.00");
    await expect(card.getByRole("link", { name: "Edit Standard clean" })).toHaveAttribute("href", editor);
    await expectNoAccessibilityViolations(page);

    await page.goto(home);
    for (const title of ["Describe your business", "Set your service area", "Add verification details", "Publish your first service"])
      await expect(step(page, title)).toContainText("Done");
    await expect(page.getByRole("main")).toContainText("Service area: Irving, TX and up to 10 km around.");
    await page.getByRole("button", { name: "Submit for review" }).click();
    await expect(notice(page, "Your business was sent for review.")).toBeVisible();
    await expect(page.getByRole("main")).toContainText("We are reviewing your business");
    await expect(page.getByRole("button", { name: "Submit for review" })).toHaveCount(0);

    // While under review the private details are shown but cannot be edited.
    await page.goto(`${home}/verification`);
    await expect(heading(page, "Saved details", 2)).toBeVisible();
    await expect(page.getByRole("main")).toContainText("E2E Clean LLC (fictional)");
    await expect(page.getByRole("main")).toContainText("Only our review team sees them");
    await expect(page.getByRole("textbox")).toHaveCount(0);
    await expectNoAccessibilityViolations(page);

    // An administrator approves it, giving a reason.
    const admin = await openInReviewQueue(browser, baseURL, /Avery Admin/, name);
    await expect(admin.page.getByRole("main")).toContainText("E2E Clean LLC (fictional)");
    await expectNoAccessibilityViolations(admin.page);
    await admin.page.getByRole("button", { name: "Approve" }).click();
    await expect(admin.page.getByRole("textbox", { name: "Reason", exact: true })).toHaveAttribute("aria-invalid", "true");
    await admin.page.getByRole("textbox", { name: "Reason", exact: true }).fill("Licence and insurance checked.");
    await admin.page.getByRole("button", { name: "Approve" }).click();
    await expect(notice(admin.page, "Provider approved.")).toBeVisible();
    await expect(admin.page.getByRole("button", { name: "Suspend" })).toBeVisible();
    const storefront = await admin.page.getByRole("link", { name: /^\/provider\// }).getAttribute("href");
    await admin.context.close();

    // The public storefront, without signing in.
    const visitorContext = await browser.newContext({ baseURL });
    const visitor = await visitorContext.newPage();
    await visitor.goto(storefront!);
    await expect(heading(visitor, name)).toBeVisible();
    await expect(visitor).toHaveTitle(new RegExp(name));
    const about = visitor.getByRole("region", { name: "About this provider" });
    await expect(about).toContainText("Verified");
    await expect(about).toContainText("Organization");
    await expect(about).toContainText("Irving, TX and up to 10 km around");
    const service = visitor.getByRole("listitem").filter({ has: heading(visitor, "Standard clean", 3) });
    await expect(service).toContainText("from $70.00");
    await expect(service).toContainText("Kitchens, bathrooms and floors.");
    await expect(service).toContainText("2 hr");
    await expect(service).toContainText("Inside windows");
    await expect(service).toContainText("$30.00");
    await expectNoAccessibilityViolations(visitor);

    // The owner sees the business is live and can change its address; the old one still works.
    await page.goto(home);
    await expect(page.getByRole("main")).toContainText("Your business is live");
    await expect(page.getByRole("link", { name: "View your storefront" })).toHaveAttribute("href", storefront!);
    await page.goto(`${home}/profile`);
    const newSlug = `e2e-renamed-${unique()}`;
    await page.getByRole("textbox", { name: "Storefront address" }).fill("Not A Slug!");
    await page.getByRole("button", { name: "Change address" }).click();
    await expect(page.getByRole("textbox", { name: "Storefront address" })).toHaveAttribute("aria-invalid", "true");
    await page.getByRole("textbox", { name: "Storefront address" }).fill(newSlug);
    await page.getByRole("button", { name: "Change address" }).click();
    await expect(notice(page, "Storefront address changed.")).toBeVisible();
    await expectNoAccessibilityViolations(page);

    await visitor.goto(storefront!);
    await expect(visitor).toHaveURL(`/provider/${newSlug}`);
    await expect(heading(visitor, name)).toBeVisible();
    await visitorContext.close();
  });

  test("a rejected business sees the reason and can fix its details and submit again", async ({ page, browser, baseURL }) => {
    const { name, home } = await onboardAndSubmit(page);

    // Support staff can look, but the API refuses their decision.
    const support = await openInReviewQueue(browser, baseURL, /Sam Support/, name);
    await support.page.getByRole("textbox", { name: "Reason", exact: true }).fill("Looks fine.");
    await support.page.getByRole("button", { name: "Approve" }).click();
    await expect(alertWith(support.page, "You don't have permission to do this.")).toBeVisible();
    await support.context.close();

    const admin = await openInReviewQueue(browser, baseURL, /Avery Admin/, name);
    await admin.page.getByRole("textbox", { name: "Reason", exact: true }).fill("Licence number could not be confirmed.");
    await admin.page.getByRole("button", { name: "Reject" }).click();
    await expect(notice(admin.page, "Provider rejected.")).toBeVisible();
    await admin.context.close();

    await page.goto(home);
    await expect(heading(page, "Why it was not approved", 3)).toBeVisible();
    await expect(page.getByRole("main")).toContainText("Licence number could not be confirmed.");
    await expect(page.getByRole("main")).toContainText("Your business was not approved");
    await expectNoAccessibilityViolations(page);

    await step(page, "Add verification details").getByRole("link").click();
    await expect(heading(page, "Why your business was not approved", 2)).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Licence number (optional)" })).toHaveValue("TX-000");
    await page.getByRole("textbox", { name: "Licence number (optional)" }).fill("TX-123");
    await page.getByRole("button", { name: "Save verification details" }).click();
    await expect(notice(page, "Verification details saved.")).toBeVisible();
    await page.getByRole("button", { name: "Submit for review" }).click();
    await expect(notice(page, "Your business was sent for review.")).toBeVisible();
    await expect(page.getByRole("main")).toContainText("We are reviewing your business");
  });
});

test.describe("business forms", () => {
  test.setTimeout(120_000);

  test("forms explain problems next to the field and keep what was typed", async ({ page }) => {
    await registerNewAccount(page);
    await page.goto("/business/new");
    await expectNoAccessibilityViolations(page);
    // Nothing chosen and no name: the API's messages land on the matching inputs.
    await page.getByRole("button", { name: "Create business" }).click();
    await expect(page.getByRole("textbox", { name: "Business name" })).toHaveAttribute("aria-invalid", "true");
    await expect(page).toHaveURL("/business/new");

    await page.getByRole("radio", { name: /Individual/ }).check();
    await page.getByRole("textbox", { name: "Business name" }).fill(`E2E Solo ${unique()}`);
    await page.getByRole("button", { name: "Create business" }).click();
    await expect(page).toHaveURL(/\/business\/[0-9a-f-]{36}\?notice=created$/);
    const home = new URL(page.url()).pathname;

    await page.goto(`${home}/service-area`);
    await expectNoAccessibilityViolations(page);
    await page.getByRole("textbox", { name: "ZIP code" }).fill("99999");
    await page.getByRole("textbox", { name: "How far you travel (km)" }).fill("10");
    await page.getByRole("button", { name: "Save service area" }).click();
    await expect(page.getByRole("textbox", { name: "ZIP code" })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "ZIP code" })).toHaveValue("99999");
    await page.getByRole("textbox", { name: "ZIP code" }).fill("75039");
    await page.getByRole("textbox", { name: "How far you travel (km)" }).fill("far");
    await page.getByRole("button", { name: "Save service area" }).click();
    await expect(page.getByRole("textbox", { name: "How far you travel (km)" })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "How far you travel (km)" })).toHaveAccessibleDescription(/whole kilometres, for example 15/);

    // Saving over someone else's changes asks for a reload instead of overwriting them.
    await page.goto(`${home}/profile`);
    await expect(page.getByRole("textbox", { name: "About your business" })).toBeVisible();
    await expectNoAccessibilityViolations(page);

    const other = await page.context().newPage();
    await other.goto(`${home}/profile`);
    await other.getByRole("textbox", { name: "About your business" }).fill("Saved first, in another tab.");
    await other.getByRole("button", { name: "Save profile" }).click();
    await expect(notice(other, "Profile saved.")).toBeVisible();
    await other.close();

    await page.getByRole("textbox", { name: "About your business" }).fill("Saved second, from an out-of-date form.");
    await page.getByRole("button", { name: "Save profile" }).click();
    await expect(alertWith(page, "Someone else saved changes while you were editing.")).toBeVisible();
    await expect(page.getByRole("textbox", { name: "About your business" })).toHaveValue("Saved second, from an out-of-date form.");
    await page.getByRole("button", { name: "Reload this page" }).click();
    await expect(page.getByRole("textbox", { name: "About your business" })).toHaveValue("Saved first, in another tab.");
  });

  test("the service editor checks prices before saving and maps the API's errors to inputs", async ({ page }) => {
    const { home } = await createBusiness(page);
    await page.goto(`${home}/services`);
    await expect(heading(page, "No services yet", 2)).toBeVisible();
    await page.getByRole("link", { name: "Add a service" }).click();
    await expect(heading(page, "Add a service")).toBeVisible();
    await expectNoAccessibilityViolations(page);
    await page.getByRole("link", { name: "Cleaning" }).click();
    await expect(page.getByRole("textbox", { name: "Service name" })).toBeVisible();
    await expectNoAccessibilityViolations(page);

    // A price that is not money is caught before anything is sent.
    await page.getByRole("textbox", { name: "Service name" }).fill("Deep clean");
    await page.getByRole("textbox", { name: "Typical length (minutes)" }).fill("90");
    await page.getByRole("textbox", { name: "Base price ($)" }).fill("sixty");
    await page.getByRole("textbox", { name: "Price per bedrooms ($)" }).fill("-1");
    await page.getByRole("button", { name: "Save service" }).click();
    await expect(page.getByRole("textbox", { name: "Base price ($)" })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "Base price ($)" })).toHaveAccessibleDescription(/dollars and cents/);
    await expect(page.getByRole("textbox", { name: "Price per bedrooms ($)" })).toHaveAccessibleDescription(/0 or more/);
    await expect(page.getByRole("textbox", { name: "Service name" })).toHaveValue("Deep clean");

    // The API's own validation (too short, missing name) is shown on the matching inputs.
    await page.getByRole("textbox", { name: "Service name" }).fill("");
    await page.getByRole("textbox", { name: "Typical length (minutes)" }).fill("5");
    await page.getByRole("textbox", { name: "Base price ($)" }).fill("19.99");
    await page.getByRole("textbox", { name: "Price per bedrooms ($)" }).fill("");
    await page.getByRole("button", { name: "Save service" }).click();
    await expect(page.getByRole("textbox", { name: "Service name" })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "Typical length (minutes)" })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "Base price ($)" })).not.toHaveAttribute("aria-invalid", "true");
    await expect(page.getByRole("textbox", { name: "Base price ($)" })).toHaveValue("19.99");

    // Add-on rows can be added and removed; a minimum charge raises the "from" price.
    await page.getByRole("textbox", { name: "Service name" }).fill("Deep clean");
    await page.getByRole("textbox", { name: "Typical length (minutes)" }).fill("90");
    await page.getByRole("textbox", { name: "Minimum charge ($) (optional)" }).fill("50");
    await page.getByRole("button", { name: "Add an add-on" }).click();
    await page.getByRole("button", { name: "Add an add-on" }).click();
    await page.getByRole("textbox", { name: "Add-on 1 name" }).fill("Removed later");
    await page.getByRole("textbox", { name: "Add-on 2 name" }).fill("Inside fridge");
    await page.getByRole("textbox", { name: "Add-on 2 price ($)" }).fill("20");
    await page.getByRole("button", { name: "Remove add-on 1" }).click();
    await expect(page.getByRole("textbox", { name: "Add-on 1 name" })).toHaveValue("Inside fridge");
    await page.getByRole("button", { name: "Save service" }).click();
    await expect(notice(page, "Service saved as a draft.")).toBeVisible();
    await expect(page.getByRole("main")).toContainText("Customers see: from $50.00");
    await expect(page.getByRole("textbox", { name: "Add-on 1 price ($)" })).toHaveValue("20.00");

    // The preview is the server's calculation, including the minimum charge.
    const preview = page.getByRole("region", { name: "Try your prices" });
    await preview.getByRole("textbox", { name: "Bedrooms", exact: true }).fill("0");
    await preview.getByRole("textbox", { name: "Bathrooms", exact: true }).fill("1");
    await preview.getByRole("combobox", { name: "Type of clean" }).selectOption("standard");
    await preview.getByRole("combobox", { name: "How often" }).selectOption("once");
    await preview.getByRole("button", { name: "Show price" }).click();
    const breakdown = preview.getByRole("table", { name: "Price breakdown" });
    await expect(breakdown.getByRole("row", { name: /Base price/ })).toContainText("$19.99");
    await expect(breakdown.getByRole("row", { name: /Total/ })).toContainText("$50.00");
    await expect(preview).toContainText("below your minimum charge");

    // Archive hides it; the list shows the new status.
    await page.getByRole("button", { name: "Archive" }).click();
    await expect(notice(page, "Service archived.")).toBeVisible();
    await page.goto(`${home}/services`);
    await expect(page.getByRole("listitem").filter({ has: heading(page, "Deep clean", 2) })).toContainText("Archived");
  });
});

test.describe("seeded data", () => {
  test("the price preview shows the server's breakdown", async ({ page }) => {
    await signInAs(page, /Olivia Owner/, "/business");
    await page.getByRole("link", { name: "Sparkle & Shine Cleaning Co." }).click();
    await expect(heading(page, "Sparkle & Shine Cleaning Co.")).toBeVisible();
    await page.getByRole("link", { name: "Manage services" }).click();
    await page.getByRole("link", { name: "Edit Home cleaning" }).click();
    await expect(heading(page, "Edit service")).toBeVisible();

    const preview = page.getByRole("region", { name: "Try your prices" });
    // Missing answers are reported by the API against each input.
    await preview.getByRole("button", { name: "Show price" }).click();
    await expect(preview.getByRole("textbox", { name: "Bathrooms", exact: true })).toHaveAttribute("aria-invalid", "true");

    await preview.getByRole("textbox", { name: "Bedrooms", exact: true }).fill("2");
    await preview.getByRole("textbox", { name: "Bathrooms", exact: true }).fill("2");
    await preview.getByRole("combobox", { name: "Type of clean" }).selectOption({ label: "Standard" });
    await preview.getByRole("combobox", { name: "How often" }).selectOption({ label: "One time" });
    await preview.getByRole("button", { name: "Show price" }).click();
    const breakdown = preview.getByRole("table", { name: "Price breakdown" });
    await expect(breakdown.getByRole("row", { name: /Base price/ })).toContainText("$65.00");
    await expect(breakdown.getByRole("row", { name: /Bedrooms/ })).toContainText("$20.00");
    await expect(breakdown.getByRole("row", { name: /Bathrooms/ })).toContainText("$30.00");
    await expect(breakdown.getByRole("row", { name: /Total/ })).toContainText("$115.00");

    // The answers stay in place; adding an add-on changes the total.
    await expect(preview.getByRole("textbox", { name: "Bedrooms", exact: true })).toHaveValue("2");
    await expect(preview.getByRole("combobox", { name: "How often" })).toHaveValue("once");
    await preview.getByRole("checkbox", { name: /Inside oven/ }).check();
    await preview.getByRole("button", { name: "Show price" }).click();
    await expect(breakdown.getByRole("row", { name: /Inside oven/ })).toContainText("$25.00");
    await expect(breakdown.getByRole("row", { name: /Total/ })).toContainText("$140.00");
    await expect(preview.getByRole("checkbox", { name: /Inside oven/ })).toBeChecked();
    await expectNoAccessibilityViolations(page);
  });

  test("the seeded storefront shows its verified badge, service menu and prices", async ({ page }) => {
    await page.goto("/provider/sparkle-and-shine-cleaning");
    await expect(heading(page, "Sparkle & Shine Cleaning Co.")).toBeVisible();
    await expect(page).toHaveTitle(/Sparkle & Shine Cleaning Co\./);
    const about = page.getByRole("region", { name: "About this provider" });
    await expect(about).toContainText("Verified");
    await expect(about).toContainText("Irving, TX and up to 20 km around");
    const service = page.getByRole("listitem").filter({ has: heading(page, "Home cleaning", 3) });
    await expect(service).toContainText("from $70.00");
    await expect(service).toContainText("Inside oven");
    await expect(service).toContainText("+ $25.00");
    await expectNoAccessibilityViolations(page);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(overflow).toBeLessThanOrEqual(0);
  });

  test("an unknown storefront address shows the not-found page", async ({ page }) => {
    await page.goto("/provider/no-such-provider-anywhere");
    await expect(heading(page, "Page not found")).toBeVisible();
  });

  test("the home page shows how many providers each open category has", async ({ page }) => {
    await page.goto("/");
    const cleaning = page.getByRole("listitem").filter({ has: heading(page, "Cleaning", 3) });
    await expect(cleaning).toContainText(/\d+ providers?/);
    const handyman = page.getByRole("listitem").filter({ has: heading(page, "Handyman", 3) });
    await expect(handyman).not.toContainText(/provider/i);
  });

  test("another owner's business is refused with a clear message", async ({ page }) => {
    await signInAs(page, /Luis Owner/, `/business/${sparkleId}`);
    await expect(heading(page, "You don't have access to this business", 2)).toBeVisible();
    await page.goto(`/business/${sparkleId}/services`);
    await expect(heading(page, "You don't have access to this business", 2)).toBeVisible();
    await expect(page.getByRole("link", { name: /Edit / })).toHaveCount(0);
  });

  test("staff can see their employer's services but not its setup", async ({ page }) => {
    await signInAs(page, /Stefan Staff/, `/business/${sparkleId}`);
    await expect(heading(page, "Sparkle & Shine Cleaning Co.")).toBeVisible();
    await expect(heading(page, "Setup and verification", 2)).toBeVisible();
    await page.goto(`/business/${sparkleId}/verification`);
    await expect(heading(page, "You don't have access to this business", 2)).toBeVisible();
    await page.goto(`/business/${sparkleId}/services`);
    await expect(heading(page, "Home cleaning", 2)).toBeVisible();
  });

  test("the admin console lists every provider with a link to its details", async ({ page }) => {
    await signInAs(page, /Avery Admin/, "/admin");
    await expect(heading(page, "Waiting for review", 2)).toBeVisible();
    const table = page.getByRole("table");
    await expect(table).toBeVisible();
    // The wide table scrolls inside its own region; the page itself must not.
    await expectNoAccessibilityViolations(page);
    // Every name in the table leads to that provider's details.
    const first = table.getByRole("link").first();
    const firstName = (await first.innerText()).trim();
    await first.click();
    await expect(heading(page, firstName)).toBeVisible();

    await page.goto(`/admin/providers/${sparkleId}`);
    await expect(heading(page, "Sparkle & Shine Cleaning Co.")).toBeVisible();
    await expect(page.getByRole("main")).toContainText("Sparkle & Shine Cleaning Co. (fictional)");
    // An active listing can only be suspended, and that needs a reason too.
    await expect(page.getByRole("button", { name: "Suspend" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Approve" })).toHaveCount(0);
    await expectNoAccessibilityViolations(page);
  });
});

test.describe("signed-in header", () => {
  test("fits small screens with a long name, and signing out still works", async ({ page }) => {
    await registerNewAccount(page, "Bartholomew Maximilian Featherstonehaugh-Montgomery the Third");
    const header = page.getByRole("banner");
    const signOut = header.getByRole("button", { name: "Sign out" });
    await expect(signOut).toBeVisible();

    const { overflow, viewport } = await page.evaluate(() => ({
      overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
      viewport: document.documentElement.clientWidth,
    }));
    expect(overflow).toBeLessThanOrEqual(0);
    // The whole button is inside the viewport, not pushed off the right edge.
    const box = await signOut.boundingBox();
    expect(box!.x).toBeGreaterThanOrEqual(0);
    expect(box!.x + box!.width).toBeLessThanOrEqual(viewport);
    expect(box!.height).toBeGreaterThanOrEqual(44);

    await signOut.click();
    await expect(page).toHaveURL("/");
    await expect(header.getByRole("link", { name: "Sign in" })).toBeVisible();
  });
});
