import { expect, test } from "@playwright/test";
import { apiUrl, expectNoAccessibilityViolations, formWith, registerNewAccount, signInAs } from "./support";

/**
 * Sprint 5: a customer posts a request, an invited provider sends an offer, the customer
 * accepts it, books a time and pays; the request ends up booked and both sides are emailed.
 * The sample provider "Lone Star Mobile Detailing" is the business near 75061 that offers car care.
 * Next.js keeps earlier pages in the document, hidden, so text is matched among visible elements only.
 */

const provider = "Lone Star Mobile Detailing";

test("a customer posts a request, accepts a provider's offer and books it", async ({ page, browser }) => {
  // Two people and a payment: longer than a single-page test.
  test.setTimeout(120_000);
  const { email } = await registerNewAccount(page);

  // ---- The customer describes the job -----------------------------------------------------
  await page.goto("/");
  await page.getByRole("link", { name: "Post a request" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Post a request" })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  const form = formWith(page, "Publish request");

  // Leaving things out is explained next to each input, and what was typed is kept.
  await form.getByLabel("ZIP code or city").fill("75061");
  await form.getByRole("button", { name: "Publish request" }).click();
  await expect(form.getByLabel("What do you need?")).toHaveAttribute("aria-invalid", "true");
  await expect(form.getByLabel("Describe the job")).toHaveAttribute("aria-invalid", "true");
  await expect(form.getByLabel("ZIP code or city")).toHaveValue("75061");

  await form.getByLabel("What do you need?").selectOption({ label: "Car care" });
  await form.getByLabel("Describe the job").fill("Full interior and exterior detail for a minivan after a road trip. Fictional test job.");
  await form.getByLabel("Up to ($)").fill("150");
  await form.getByRole("button", { name: "Publish request" }).click();

  await expect(page.getByRole("status").filter({ hasText: "Your request is published." })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: "Car care request" })).toBeVisible();
  await expect(page.getByText("Waiting for offers", { exact: true }).filter({ visible: true })).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: "up to $150.00" })).toBeVisible();
  const reference = await page.getByRole("definition").filter({ hasText: /^RQ-[0-9A-F]{8}$/ }).innerText();
  const requestUrl = page.url().split("?")[0];
  await expectNoAccessibilityViolations(page);

  // ---- The invited business answers ---------------------------------------------------------
  const providerContext = await browser.newContext({ baseURL: new URL(page.url()).origin, reducedMotion: "reduce" });
  const business = await providerContext.newPage();
  await signInAs(business, /Luis Owner/, "/business");
  await business.getByRole("link", { name: provider }).click();
  await business.getByRole("link", { name: "See requests" }).click();
  await expect(business.getByRole("heading", { level: 1, name: "Requests from customers" })).toBeVisible();
  const waiting = business.getByRole("list", { name: "Requests waiting for your offer" }).getByRole("listitem").filter({ hasText: reference });
  await expect(waiting).toHaveCount(1);
  await expect(waiting.getByRole("heading", { name: "Car care in Irving 75061" })).toBeVisible();
  // The business sees the job and the area, never who asked.
  await expect(waiting).not.toContainText(email);
  await expectNoAccessibilityViolations(business);
  await waiting.getByRole("link", { name: `Send an offer for ${reference}` }).click();

  await expect(business.getByRole("heading", { level: 1, name: "Car care in Irving" })).toBeVisible();
  const offer = formWith(business, "Send offer");
  await offer.getByRole("button", { name: "Send offer" }).click();
  await expect(offer.getByLabel("Your price ($)")).toHaveAttribute("aria-invalid", "true");
  await offer.getByLabel("Your price ($)").fill("135");
  await offer.getByLabel("What is included").fill("Hand wash, wax, vacuum, seats and carpets shampooed.");
  await offer.getByLabel("What is not included (optional)").fill("Engine bay.");
  await offer.getByRole("button", { name: "Send offer" }).click();
  await expect(business.getByRole("status").filter({ hasText: "Your offer was sent." })).toBeVisible();
  await expect(business.getByText("Waiting for an answer", { exact: true }).filter({ visible: true })).toBeVisible();
  await expectNoAccessibilityViolations(business);

  // The customer is emailed about the offer (delivered from the outbox a few seconds later).
  await expect(async () => {
    const messages: { subject: string }[] = await (await page.request.get(`${apiUrl}/v1/dev/mailbox?to=${encodeURIComponent(email)}`)).json();
    expect(messages.map((message) => message.subject)).toContain("You have an offer for your Car care");
  }).toPass({ timeout: 30_000 });

  // ---- The customer compares and accepts ----------------------------------------------------
  await page.goto(requestUrl);
  await expect(page.getByText("Offers received", { exact: true }).filter({ visible: true })).toBeVisible();
  const offers = page.getByRole("list", { name: "Offers" }).getByRole("listitem");
  await expect(offers).toHaveCount(1);
  await expect(offers.first()).toContainText("$135.00");
  await expect(offers.first()).toContainText("Hand wash, wax, vacuum");
  await expectNoAccessibilityViolations(page);
  await page.getByRole("button", { name: `Accept offer from ${provider}` }).click();

  // Accepting leads straight to choosing a time for the agreed price.
  await expect(page.getByRole("heading", { level: 1, name: "Book Mobile detailing" })).toBeVisible();
  await page.getByRole("link", { name: "Later dates" }).click();
  await expect(page.getByRole("link", { name: "Earlier dates" })).toBeVisible();
  const checkout = formWith(page, "Continue to payment");
  const times = checkout.getByRole("radio");
  await expect(times.first()).toBeVisible();
  await checkout.getByLabel("Street address").fill("12 Example Street");
  // Other tests book the same provider at the same moment; a taken time is simply chosen again.
  await expect(async () => {
    const count = await times.count();
    await times.nth(Math.floor(Math.random() * count)).check();
    await checkout.getByRole("button", { name: "Continue to payment" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Pay for your booking" })).toBeVisible({ timeout: 5000 });
  }).toPass();
  await expect(page.getByRole("definition").filter({ hasText: "$135.00" })).toBeVisible();
  await page.getByRole("button", { name: "Pay now" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Payment received. Your booking is confirmed." })).toBeVisible();

  // ---- Afterwards: the request is booked, and the business sees it too ----------------------
  await expect(async () => {
    await page.goto(requestUrl);
    await expect(page.getByText("Booked", { exact: true }).filter({ visible: true })).toBeVisible({ timeout: 3_000 });
  }).toPass({ timeout: 40_000 });
  await expect(page.getByRole("button", { name: /Accept offer/ })).toHaveCount(0);
  await page.goto("/account/requests");
  await expect(page.getByRole("list", { name: "Your requests" }).getByRole("listitem").filter({ hasText: reference })).toContainText("Booked");

  await business.reload();
  await expect(business.getByText("The customer booked and paid. The job is on your calendar.").filter({ visible: true })).toBeVisible();
  await providerContext.close();
});

test("requests are private to the customer who made them", async ({ page }) => {
  await page.goto("/requests/new");
  // Guests are asked to sign in first.
  await expect(page).toHaveURL(/\/sign-in\?next=%2Frequests%2Fnew/);
  await registerNewAccount(page);
  await page.goto("/requests/00000000-0000-0000-0000-000000000000");
  await expect(page.getByRole("heading", { level: 1, name: /not found/i })).toBeVisible();
  await page.goto("/account/requests");
  await expect(page.getByRole("heading", { level: 2, name: "No requests yet" })).toBeVisible();
});
