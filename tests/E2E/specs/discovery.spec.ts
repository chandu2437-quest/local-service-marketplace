import { expect, test, type Page } from "@playwright/test";
import { apiUrl, expectNoAccessibilityViolations, formWith } from "./support";

/**
 * Sprint 3: a guest finds providers near a place, sees totals for one job, compares
 * them and saves a price. The same job must show the same total on every page.
 * The local database also holds businesses created by other tests, so journeys work with
 * whichever providers are listed and exact amounts are checked on the seeded ones.
 */

const money = /\$\d[\d,]*\.\d{2}/;

async function chooseLocation(page: Page, place: string, next = "/") {
  await page.goto(`/location?next=${encodeURIComponent(next)}`);
  const form = formWith(page, "Use this location");
  await form.getByLabel("ZIP code or city").fill(place);
  await form.getByRole("button", { name: "Use this location" }).click();
  await expect(page).toHaveURL((url) => !url.pathname.startsWith("/location"));
}

async function noSidewaysScroll(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
}

async function seededServiceId(page: Page, providerSlug: string): Promise<string> {
  const services: { id: string }[] = await (await page.request.get(`${apiUrl}/v1/providers/${providerSlug}/services`)).json();
  return services[0].id;
}

test("a guest picks a location, compares two providers for the same job and saves a price", async ({ page }) => {
  // No location yet: the results page asks for one first, then shows providers.
  await page.goto("/services/residential-cleaning");
  await expect(page.getByRole("heading", { level: 1, name: "Cleaning" })).toBeVisible();
  const location = formWith(page, "Show providers");
  await location.getByLabel("ZIP code or city").fill("Irving");
  await location.getByRole("button", { name: "Show providers" }).click();
  await expect(page.getByRole("heading", { name: /with a price for your job/ })).toBeVisible();
  await expect(page.getByText("In Irving, TX 75038.")).toBeVisible();

  // Describe the job; every total on the page is for exactly these answers.
  const job = formWith(page, "Update prices");
  await job.getByLabel("Bedrooms").fill("2");
  await job.getByLabel("Bathrooms").fill("2");
  await job.getByRole("button", { name: "Update prices" }).click();
  await expect(page).toHaveURL(/input\.bedrooms=2/);
  await expect(page.getByText(/Bedrooms: 2 · Bathrooms: 2 · Type of clean: Standard · How often: One time/)).toBeVisible();
  await expectNoAccessibilityViolations(page);
  await noSidewaysScroll(page);

  // Pick the first two providers and remember what the results say they cost.
  const cards = page.getByRole("listitem").filter({ has: page.getByRole("checkbox", { name: /^Compare / }) });
  await expect(cards.nth(1)).toBeVisible();
  const picks: { name: string; total: string }[] = [];
  for (const card of [cards.nth(0), cards.nth(1)]) {
    const name = (await card.getByRole("heading", { level: 3 }).innerText()).trim();
    const total = money.exec(await card.innerText())![0];
    await card.getByRole("checkbox", { name: `Compare ${name}` }).check();
    picks.push({ name, total });
  }
  await expect(page.getByRole("status").filter({ hasText: "2 selected to compare." })).toBeVisible();
  await page.getByRole("button", { name: "Compare selected" }).click();

  // Side by side: the same job, the same totals.
  await expect(page.getByRole("heading", { level: 1, name: "Compare providers" })).toBeVisible();
  const table = page.getByRole("table", { name: "Providers side by side for the same job" });
  await expect(table.getByRole("columnheader")).toHaveCount(3);
  const totals = table.getByRole("row", { name: /^Total price/ }).getByRole("cell");
  for (const [index, pick] of picks.entries()) {
    await expect(table.getByRole("columnheader", { name: pick.name })).toBeVisible();
    await expect(totals.nth(index)).toHaveText(pick.total);
  }
  await expectNoAccessibilityViolations(page);
  await noSidewaysScroll(page);

  // Price details for the first pick: still the same total, explained line by line.
  await page.getByRole("link", { name: `See price details for ${picks[0].name}` }).click();
  await expect(page.getByRole("heading", { level: 1, name: new RegExp(` by ${picks[0].name.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}$`) })).toBeVisible();
  const breakdown = page.getByRole("table", { name: "Price for your job" });
  await expect(breakdown.getByRole("row", { name: /^Total/ }).getByRole("cell")).toHaveText(picks[0].total);
  await expectNoAccessibilityViolations(page);

  // Saving freezes it.
  await page.getByRole("button", { name: "Save this price" }).click();
  await expect(page).toHaveURL(/\/quotes\/[0-9a-f-]{36}$/);
  await expect(page.getByText("Price saved", { exact: true })).toBeVisible();
  await expect(page.getByRole("table", { name: "Saved price" }).getByRole("row", { name: /^Total/ }).getByRole("cell")).toHaveText(picks[0].total);
  await expect(page.getByRole("status").filter({ hasText: /This price is held for the next (59 minutes|1 hour)/ })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  await noSidewaysScroll(page);
});

test("extras change the price, and the saved price matches what was shown", async ({ page }) => {
  await chooseLocation(page, "75038");
  const maria = await seededServiceId(page, "marias-home-cleaning");
  await page.goto(`/quote?service=${maria}&input.bedrooms=2&input.bathrooms=2&input.cleaningType=standard&input.frequency=once`);
  await expect(page.getByRole("heading", { level: 1, name: "Apartment cleaning by Maria's Home Cleaning" })).toBeVisible();
  const total = page.getByRole("table", { name: "Price for your job" }).getByRole("row", { name: /^Total/ }).getByRole("cell");
  await expect(total).toHaveText("$97.00");

  const job = formWith(page, "Update price");
  await job.getByLabel("One load of laundry (+ $15.00)").check();
  await job.getByLabel("Type of clean").selectOption("deep");
  await job.getByRole("button", { name: "Update price" }).click();
  await expect(total).toHaveText("$152.00");
  await expect(page.getByRole("rowheader", { name: "One load of laundry" })).toBeVisible();

  await page.getByRole("button", { name: "Save this price" }).click();
  await expect(page).toHaveURL(/\/quotes\//);
  const saved = page.getByRole("table", { name: "Saved price" });
  await expect(saved.getByRole("row", { name: /^Total/ }).getByRole("cell")).toHaveText("$152.00");
  await expect(page.getByRole("definition").filter({ hasText: "Deep clean" })).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: "One load of laundry" })).toBeVisible();
  await expect(page.getByText(/^Reference [0-9A-F]{8}$/)).toBeVisible();
});

test("answers that make no sense are explained next to the question", async ({ page }) => {
  await chooseLocation(page, "75038");
  await page.goto("/services/residential-cleaning?input.bedrooms=two&input.bathrooms=0&input.cleaningType=standard&input.frequency=once&max=cheap");
  const job = formWith(page, "Update prices");
  await expect(job.getByLabel("Bedrooms")).toHaveAttribute("aria-invalid", "true");
  await expect(job.getByText("Enter a whole number.")).toBeVisible();
  await expect(job.getByText("Enter a price in dollars, for example 120.")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Check your answers" })).toBeVisible();

  // The API's own rule (at least one bathroom) is shown the same way.
  await job.getByLabel("Bedrooms").fill("2");
  await job.getByLabel("Highest total (optional)").fill("");
  await job.getByRole("button", { name: "Update prices" }).click();
  await expect(formWith(page, "Update prices").getByText("Must be at least 1.")).toBeVisible();
});

test("only providers who come to the place are listed, with nearby ones on request", async ({ page }) => {
  // Dallas 75204 is beyond Maria's usual 12 km but close enough to ask.
  await chooseLocation(page, "75204");
  await page.goto("/services/residential-cleaning?type=individual");
  await expect(page.getByRole("heading", { name: /with a price for your job|No providers come to Dallas/ }).first()).toBeVisible();
  const maria = page.getByRole("listitem").filter({ has: page.getByRole("heading", { level: 3, name: "Maria's Home Cleaning" }) });
  await expect(maria).toHaveCount(0);

  await page.getByRole("link", { name: /just outside their usual area/ }).first().click();
  await expect(maria).toHaveCount(1);
  await expect(maria.getByText("Just outside this provider's usual area. Ask them before you book.")).toBeVisible();
  await expect(maria.getByText("Individual", { exact: true })).toBeVisible();

  // The price can be seen there but not saved.
  await maria.getByRole("link", { name: "See price details" }).click();
  await expect(page.getByRole("status").filter({ hasText: "just outside this provider's usual area" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Save this price" })).toHaveCount(0);
});

test("an unknown place is refused with a clear message", async ({ page }) => {
  await page.goto("/location");
  const form = formWith(page, "Use this location");
  await form.getByLabel("ZIP code or city").fill("99999");
  await form.getByRole("button", { name: "Use this location" }).click();
  await expect(form.getByText("We don't recognise that ZIP code or city yet.")).toBeVisible();
  await expect(form.getByLabel("ZIP code or city")).toHaveValue("99999");
  await expectNoAccessibilityViolations(page);
});

test("search finds services by another word for them and businesses by name", async ({ page }) => {
  await page.goto("/");
  await page.getByLabel("Search for a service or business").fill("maid");
  await page.getByRole("button", { name: "Find services" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Search" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "Services" })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  await page.getByRole("link", { name: "Cleaning", exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Cleaning" })).toBeVisible();

  await page.goto("/search?q=lone+star");
  await expect(page.getByRole("link", { name: "Lone Star Mobile Detailing" })).toBeVisible();
  await page.goto("/search?q=repairs");
  await expect(page.getByText("Coming soon", { exact: true })).toBeVisible();
  await page.goto("/search?q=zzzzzz");
  await expect(page.getByRole("heading", { name: 'Nothing found for "zzzzzz"' })).toBeVisible();
});

test("a storefront leads to a price for one of its services", async ({ page }) => {
  await page.goto("/provider/lone-star-mobile-detailing");
  await page.getByRole("link", { name: "Get a price for Mobile detailing" }).click();
  const location = formWith(page, "Show the price");
  await location.getByLabel("ZIP code or city").fill("75061");
  await location.getByRole("button", { name: "Show the price" }).click();

  const total = page.getByRole("table", { name: "Price for your job" }).getByRole("row", { name: /^Total/ }).getByRole("cell");
  await expect(total).toHaveText("$49.00");
  const job = formWith(page, "Update price");
  await job.getByLabel("Vehicle type").selectOption("suv");
  await job.getByLabel("Package").selectOption("full");
  await job.getByRole("button", { name: "Update price" }).click();
  await expect(total).toHaveText("$164.00");
});

test("the home page links each open service to its providers", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("link", { name: "Car care", exact: true }).click();
  await expect(page).toHaveURL(/\/services\/mobile-car-detailing/);
  await expect(page.getByRole("heading", { level: 1, name: "Car care" })).toBeVisible();
});

test("comparison explains what to do when nothing was picked", async ({ page }) => {
  await page.goto("/compare");
  await expect(page.getByRole("heading", { name: "Nothing to compare yet" })).toBeVisible();
  await page.goto("/quotes/00000000-0000-4000-8000-000000000000");
  await expect(page.getByRole("heading", { name: /couldn't find that page/ })).toBeVisible();
});

test("businesses that have not joined are shown apart from ours, credited to their source", async ({ page }) => {
  await chooseLocation(page, "75038", "/services/residential-cleaning");
  await expect(page.getByRole("heading", { name: /with a price for your job/ })).toBeVisible();

  const outside = page.getByRole("region", { name: "More cleaning businesses near Irving" });
  await expect(outside).toBeVisible();
  await expect(outside.getByText("Not yet on Scoutzo Services")).toBeVisible();
  await expect(outside.getByText("Sample data")).toBeVisible();
  await expect(outside.getByText(/These details come from Sample directory/)).toBeVisible();
  await expect(outside.getByRole("listitem")).toHaveCount(5);
  const first = outside.getByRole("listitem").filter({ has: page.getByRole("heading", { level: 3, name: "Irving Cleaning Co. (sample)" }) });
  await expect(first.getByText(/out of 5 \(\d+ ratings?\)/)).toBeVisible();
  await expect(first.getByRole("link", { name: /^Call Irving Cleaning Co\./ })).toHaveAttribute("href", /^tel:97255501\d\d$/);
  await expect(first.getByRole("link", { name: "Website of Irving Cleaning Co. (sample)" })).toHaveAttribute("href", /\.example\/$/);
  // They cannot be compared or booked: no checkbox and no storefront link.
  await expect(outside.getByRole("checkbox")).toHaveCount(0);
  await expect(outside.getByRole("link", { name: "View storefront" })).toHaveCount(0);
  await expect(outside.getByRole("link", { name: "List your business" })).toHaveAttribute("href", "/business");
  await expectNoAccessibilityViolations(page);
  await noSidewaysScroll(page);

  // A service nobody has joined yet still has someone to call.
  await page.goto("/services/handyman");
  await expect(page.getByRole("heading", { name: "Coming soon" })).toBeVisible();
  await expect(page.getByRole("region", { name: "More handyman businesses near Irving" }).getByRole("listitem")).toHaveCount(5);
});
