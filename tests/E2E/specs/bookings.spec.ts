import { expect, test, type Page } from "@playwright/test";
import { apiUrl, expectNoAccessibilityViolations, formWith, newCustomerToken, registerNewAccount, signInAs } from "./support";

/**
 * Sprint 4: a customer reserves a time, pays in the sandbox and is confirmed by the
 * processor's event; the provider sees the job and carries it out.
 * Tests run in parallel against the same sample providers, so each picks a time at random.
 */

const detailing = "lone-star-mobile-detailing";
const scope = "input.vehicleType=sedan&input.package=exterior";

async function serviceId(page: Page, providerSlug: string): Promise<string> {
  const services: { id: string }[] = await (await page.request.get(`${apiUrl}/v1/providers/${providerSlug}/services`)).json();
  return services[0].id;
}

async function chooseLocation(page: Page, place: string) {
  await page.goto("/location");
  const form = formWith(page, "Use this location");
  await form.getByLabel("ZIP code or city").fill(place);
  await form.getByRole("button", { name: "Use this location" }).click();
  await expect(page).toHaveURL((url) => !url.pathname.startsWith("/location"));
}

/** Books and pays for a job through the API, as a new customer. Returns the booking reference. */
async function bookThroughApi(page: Page, providerSlug: string): Promise<string> {
  const headers = { Authorization: `Bearer ${await newCustomerToken(page)}` };
  const id = await serviceId(page, providerSlug);
  const json = async (response: Awaited<ReturnType<Page["request"]["post"]>>) => {
    expect(response.ok(), `${response.url()} -> ${response.status()}`).toBe(true);
    return response.json();
  };
  const quote = await json(await page.request.post(`${apiUrl}/v1/quotes`, {
    headers, data: { serviceId: id, location: "75061", inputs: { vehicleType: "sedan", package: "exterior" } },
  }));
  const availability = await json(await page.request.get(`${apiUrl}/v1/services/${id}/slots?days=14`));
  const starts: string[] = availability.days.flatMap((day: { slots: { startUtc: string }[] }) => day.slots.map((slot) => slot.startUtc));
  // Another test may take the same time first; try a few different ones.
  for (let attempt = 0; attempt < 5; attempt++) {
    const startUtc = starts[Math.floor(Math.random() * starts.length)];
    const held = await page.request.post(`${apiUrl}/v1/holds`, { headers, data: { quoteId: quote.id, startUtc } });
    if (held.status() === 409) continue;
    const hold = await json(held);
    const booking = await json(await page.request.post(`${apiUrl}/v1/bookings`, {
      headers: { ...headers, "Idempotency-Key": crypto.randomUUID() },
      data: { holdId: hold.id, address: { line1: "12 Example Street", city: "Irving", region: "TX", postalCode: "75061" } },
    }));
    await json(await page.request.post(`${apiUrl}/v1/payments/sandbox/bookings/${booking.id}/simulate`, { headers, data: { outcome: "succeeded" } }));
    return booking.reference;
  }
  throw new Error("No free time could be reserved.");
}

test("a customer books a time, pays in the sandbox, and cancels for a refund", async ({ page }) => {
  await registerNewAccount(page);
  await chooseLocation(page, "75061");

  // Price, then save it and start booking.
  await page.goto(`/quote?service=${await serviceId(page, detailing)}&${scope}`);
  await expect(page.getByRole("table", { name: "Price for your job" }).getByRole("row", { name: /^Total/ }).getByRole("cell")).toHaveText("$49.00");
  await page.getByRole("button", { name: "Save this price" }).click();
  await page.getByRole("link", { name: "Book this price" }).click();

  // Time and address.
  await expect(page.getByRole("heading", { level: 1, name: "Book Mobile detailing" })).toBeVisible();
  await expect(page.getByText("Times are shown in Central Time, the provider's local time.")).toBeVisible();
  await expectNoAccessibilityViolations(page);
  // Look a few days ahead, where cancelling is still free of charge.
  await page.getByRole("link", { name: "Later dates" }).click();
  await expect(page.getByRole("link", { name: "Earlier dates" })).toBeVisible();
  const checkout = formWith(page, "Continue to payment");
  const times = checkout.getByRole("radio");
  await expect(times.first()).toBeVisible();

  // Leaving the time out is explained.
  await checkout.getByLabel("Street address").fill("12 Example Street");
  await checkout.getByRole("button", { name: "Continue to payment" }).click();
  await expect(checkout.getByRole("alert").filter({ hasText: "Choose a time." })).toBeVisible();
  await expect(checkout.getByLabel("Street address")).toHaveValue("12 Example Street");
  await expect(checkout.getByLabel("ZIP code")).toHaveValue("75061");

  // Other tests book the same provider at the same moment; a taken time is simply chosen again.
  await expect(async () => {
    const count = await times.count();
    await times.nth(Math.floor(Math.random() * count)).check();
    await checkout.getByRole("button", { name: "Continue to payment" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Pay for your booking" })).toBeVisible({ timeout: 5000 });
  }).toPass();

  // Sandbox payment: a declined attempt changes nothing, then a successful one confirms.
  await expect(page.getByRole("status").filter({ hasText: /Your time is reserved for \d+ more minutes?/ })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  await page.getByRole("button", { name: "Simulate a declined card" }).click();
  await expect(page.getByRole("alert").filter({ hasText: "That payment was declined. Nothing was charged." })).toBeVisible();
  await page.getByRole("button", { name: "Pay now" }).click();

  await expect(page.getByRole("status").filter({ hasText: "Payment received. Your booking is confirmed." })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: /^Booking BK-[0-9A-F]{8}$/ })).toBeVisible();
  const reference = (await page.getByRole("heading", { level: 1 }).innerText()).replace("Booking ", "");
  await expect(page.getByText("Confirmed", { exact: true })).toBeVisible();
  await expect(page.getByText("12 Example Street, Irving, TX 75061")).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: "$49.00" })).toContainText("Paid.");
  await expectNoAccessibilityViolations(page);

  // It is in the customer's list.
  await page.getByRole("link", { name: "All your bookings" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Your bookings" })).toBeVisible();
  const row = page.getByRole("listitem").filter({ hasText: reference });
  await expect(row.getByText("Confirmed", { exact: true })).toBeVisible();
  await row.getByRole("link", { name: "Mobile detailing with Lone Star Mobile Detailing" }).click();

  // Cancelling well ahead refunds in full.
  const cancel = formWith(page, "Cancel booking");
  await expect(cancel.getByText("You will be refunded in full.")).toBeVisible();
  await cancel.getByLabel("Reason for cancelling (optional)").fill("Plans changed");
  await cancel.getByRole("button", { name: "Cancel booking" }).click();
  await expect(page.getByRole("status").filter({ hasText: "The booking was cancelled." })).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: "$49.00" })).toContainText("Refunded in full.");
  await expect(page.getByRole("button", { name: "Cancel booking" })).toHaveCount(0);
});

test("booking asks guests to sign in and comes back afterwards", async ({ page }) => {
  await chooseLocation(page, "75061");
  await page.goto(`/quote?service=${await serviceId(page, detailing)}&${scope}`);
  await page.getByRole("button", { name: "Save this price" }).click();
  await expect(page).toHaveURL(/\/quotes\/[0-9a-f-]{36}$/);
  const checkoutPath = new URL(page.url()).pathname.replace("/quotes/", "/checkout/");
  await page.getByRole("link", { name: "Book this price" }).click();
  await expect(page).toHaveURL(new RegExp(`/sign-in\\?next=${encodeURIComponent(checkoutPath)}`));
  await expect(page.getByRole("heading", { level: 1, name: "Sign in" })).toBeVisible();
});

test("a provider manages their calendar and carries out a paid job", async ({ page }) => {
  const reference = await bookThroughApi(page, detailing);

  await signInAs(page, /Luis Owner/, "/business");
  await page.getByRole("link", { name: "Lone Star Mobile Detailing", exact: true }).click();
  await page.getByRole("link", { name: "Open calendar" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Calendar and bookings" })).toBeVisible();
  await expect(page.getByText("All times are in Central Time.")).toBeVisible();
  await expect(page.getByText("Ready", { exact: true })).toBeVisible();
  await expectNoAccessibilityViolations(page);

  // The paid job is listed with the customer's address, and moves through its steps.
  const job = page.getByRole("listitem").filter({ has: page.getByRole("heading", { level: 3, name: new RegExp(reference) }) });
  await expect(job.getByText("12 Example Street, Irving, TX 75061")).toBeVisible();
  await job.getByRole("button", { name: new RegExp(`^Start job ${reference}`) }).click();
  await expect(page.getByRole("status").filter({ hasText: "Job started." })).toBeVisible();
  await job.getByRole("button", { name: new RegExp(`^Mark as completed ${reference}`) }).click();
  await expect(page.getByRole("status").filter({ hasText: "Job marked as completed." })).toBeVisible();
  await expect(job).toHaveCount(0);

  // Working hours show what is saved and can be saved again.
  const hours = formWith(page, "Save working hours");
  await expect(hours.getByLabel("Monday", { exact: true })).toBeChecked();
  await expect(hours.getByLabel("Sunday", { exact: true })).not.toBeChecked();
  await expect(hours.getByLabel("Monday opens")).toHaveValue("08:00");
  await hours.getByRole("button", { name: "Save working hours" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Working hours saved." })).toBeVisible();

  // Time off far in the future (so it does not disturb other tests), then removed again.
  const day = new Date(Date.now() + 50 * 86_400_000).toISOString().slice(0, 10);
  const note = `Test ${Math.random().toString(36).slice(2, 8)}`;
  const timeOff = formWith(page, "Block this time");
  await timeOff.getByLabel("Date").fill(day);
  await timeOff.getByLabel("From").fill("10:00");
  await timeOff.getByLabel("Until").fill("12:00");
  await timeOff.getByLabel("Note (optional)").fill(note);
  await timeOff.getByRole("button", { name: "Block this time" }).click();
  await expect(page.getByRole("status").filter({ hasText: "That time is now blocked." })).toBeVisible();
  const blocked = page.getByRole("listitem").filter({ hasText: note });
  await expect(blocked).toContainText("10:00 AM");
  await blocked.getByRole("button", { name: /^Remove time off/ }).click();
  await expect(page.getByRole("status").filter({ hasText: "Time off removed." })).toBeVisible();
  await expect(blocked).toHaveCount(0);
});

test("working hours that make no sense are explained", async ({ page }) => {
  await signInAs(page, /Maria Individual/, "/business");
  await page.getByRole("link", { name: "Maria's Home Cleaning", exact: true }).click();
  await page.getByRole("link", { name: "Open calendar" }).click();
  const hours = formWith(page, "Save working hours");
  await hours.getByLabel("Tuesday opens").fill("18:00");
  await hours.getByLabel("Tuesday closes").fill("09:00");
  await hours.getByRole("button", { name: "Save working hours" }).click();
  await expect(hours.getByText("Must be after the start time.")).toBeVisible();
  await expect(hours.getByLabel("Tuesday opens")).toHaveValue("18:00");
});
