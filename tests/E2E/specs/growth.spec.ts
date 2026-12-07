import { expect, test } from "@playwright/test";
import { apiUrl, bookAndPay, expectNoAccessibilityViolations, formWith, newApprovedBusiness, newCustomer, sampleToken, signInAs, signInWithPassword, statusMessage } from "./support";

/**
 * Sprint 6, growth: verified reviews, deals and the figures providers and staff see.
 */

test("a customer reviews a completed job; it shows on the storefront until an admin hides it", async ({ page, browser, baseURL }) => {
  const customer = await newCustomer(page);
  const booking = await bookAndPay(page, customer.token);
  const words = `Shiny and on time ${Math.random().toString(36).slice(2, 8)}`;

  // The provider carries out the job.
  const owner = { Authorization: `Bearer ${await sampleToken(page, /Luis Owner/)}` };
  for (const step of ["start", "complete"])
    expect((await page.request.post(`${apiUrl}/v1/provider/bookings/${booking.id}/${step}`, { headers: owner })).ok()).toBe(true);

  // The customer rates it from the booking page.
  await page.goto(`/sign-in?next=${encodeURIComponent(`/bookings/${booking.id}`)}`);
  await signInWithPassword(page, customer.email, customer.password);
  await expect(page.getByRole("heading", { name: "Review this job" })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  const review = formWith(page, "Publish review");
  await review.getByRole("button", { name: "Publish review" }).click();
  await expect(review.getByText("Choose a number of stars.")).toBeVisible();
  await review.getByRole("radio", { name: /^5 stars/ }).check();
  await review.getByLabel("Tell others about it (optional)").fill(words);
  await review.getByRole("button", { name: "Publish review" }).click();
  await expect(statusMessage(page, "Thank you. Your review is published.")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Your review" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Publish review" })).toHaveCount(0);

  // Anyone sees it on the storefront, by first name and initial.
  await page.goto("/provider/lone-star-mobile-detailing");
  const published = page.getByRole("article").filter({ hasText: words });
  await expect(published).toContainText("Erin E.");
  await expect(published).toContainText("5 out of 5 stars");
  await expectNoAccessibilityViolations(page);

  // An admin hides it with a reason; it is gone from the storefront.
  const context = await browser.newContext({ baseURL });
  const admin = await context.newPage();
  await signInAs(admin, /Avery Admin/, "/admin/reviews");
  const row = admin.getByRole("listitem").filter({ hasText: words });
  await expect(row).toContainText(booking.reference);
  await row.getByRole("textbox", { name: /^Reason to hide/ }).fill("Hidden by an end-to-end test.");
  await row.getByRole("button", { name: /^Hide review/ }).click();
  await expect(statusMessage(admin, "Review hidden.")).toBeVisible();
  await expect(admin.getByRole("listitem").filter({ hasText: words })).toContainText("Hidden because: Hidden by an end-to-end test.");
  await expectNoAccessibilityViolations(admin);
  await context.close();

  await page.reload();
  await expect(page.getByRole("heading", { name: "Reviews" })).toBeVisible();
  await expect(page.getByRole("article").filter({ hasText: words })).toHaveCount(0);
});

test("a business runs a deal that customers see, then ends it", async ({ page, browser, baseURL }) => {
  const business = await newApprovedBusiness(page);
  const title = `Opening week ${Math.random().toString(36).slice(2, 8)}`;

  await page.goto(`/sign-in?next=${encodeURIComponent(`/business/${business.id}`)}`);
  await signInWithPassword(page, business.owner.email, business.owner.password);
  await expect(page.getByRole("heading", { name: "How you are doing" })).toBeVisible();
  await expect(page.getByRole("main")).toContainText("Earned this month");
  await page.getByRole("link", { name: "Manage deals" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Deals" })).toBeVisible();

  // Mistakes are explained next to the field.
  const form = formWith(page, "Start deal");
  await form.getByLabel("Service").selectOption({ label: "Tidy up" });
  await form.getByLabel("Name of the deal").fill(title);
  await form.getByLabel("Percent off").fill("95");
  await form.getByLabel("Last day").fill(new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10));
  await form.getByRole("button", { name: "Start deal" }).click();
  await expect(form.getByLabel("Percent off")).toHaveAttribute("aria-invalid", "true");
  await form.getByLabel("Percent off").fill("20");
  await form.getByRole("button", { name: "Start deal" }).click();
  await expect(statusMessage(page, "Your deal is running.")).toBeVisible();
  const running = page.getByRole("listitem").filter({ hasText: title });
  await expect(running).toContainText("20% off Tidy up");
  await expect(running).toContainText("Running");
  await expectNoAccessibilityViolations(page);

  // A guest sees it on the storefront and among the deals near them, with the lower starting price.
  const context = await browser.newContext({ baseURL });
  const guest = await context.newPage();
  await guest.goto(`/provider/${business.slug}`);
  const onStorefront = guest.getByRole("listitem").filter({ hasText: title });
  await expect(onStorefront).toContainText("From $52.00 with the deal.");
  await expectNoAccessibilityViolations(guest);
  await guest.goto("/location?next=/deals");
  const where = formWith(guest, "Use this location");
  await where.getByLabel("ZIP code or city").fill("75038");
  await where.getByRole("button", { name: "Use this location" }).click();
  await expect(guest.getByRole("heading", { level: 1, name: "Deals near you" })).toBeVisible();
  await expect(guest.getByRole("listitem").filter({ hasText: title })).toContainText(business.name);
  await expectNoAccessibilityViolations(guest);

  // The price the guest gets includes the deal as its own line.
  const quote = await guest.request.post(`${apiUrl}/v1/quotes`, {
    data: { serviceId: business.serviceId, location: "75038", inputs: { bedrooms: 2, bathrooms: 2, cleaningType: "standard", frequency: "once" } },
  });
  const saved = await quote.json();
  await guest.goto(`/quotes/${saved.id}`);
  await expect(guest.getByRole("main")).toContainText(`Deal: ${title} (20% off)`);
  await expect(guest.getByRole("main")).toContainText("$80.00");
  await context.close();

  // The owner ends it.
  await running.getByRole("button", { name: /^End deal/ }).click();
  await expect(statusMessage(page, "The deal has ended.")).toBeVisible();
  await expect(page.getByRole("listitem").filter({ hasText: title })).toContainText("Ended");
  await page.goto(`/provider/${business.slug}`);
  await expect(page.getByRole("heading", { name: "Services" })).toBeVisible();
  // Earlier pages stay mounted but hidden, so only what is on screen counts.
  await expect(page.getByRole("heading", { level: 2, name: "Deals", exact: true }).filter({ visible: true })).toHaveCount(0);
});

test("staff read the monthly report", async ({ page }) => {
  await signInAs(page, /Sam Support/, "/admin/reports");
  await expect(page.getByRole("heading", { level: 1, name: "Reports" })).toBeVisible();
  await expect(page.getByRole("main")).toContainText("jobs completed since the start");
  const thisMonth = new Intl.DateTimeFormat("en-US", { month: "long", year: "numeric", timeZone: "UTC" }).format(new Date());
  await expect(page.getByRole("rowheader", { name: thisMonth })).toBeVisible();
  await expectNoAccessibilityViolations(page);
});
