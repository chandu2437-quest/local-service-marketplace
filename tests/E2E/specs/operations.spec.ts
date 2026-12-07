import { expect, test, type Browser } from "@playwright/test";
import { apiUrl, bookAndPay, expectNoAccessibilityViolations, formWith, newCustomer, signInAs, signInWithPassword, statusMessage } from "./support";

/**
 * Sprint 6, operations: a customer reports a problem with a booking; staff answer, refund
 * and resolve it; an admin checks that the books add up and reads the audit log.
 */

async function staffSession(browser: Browser, baseURL: string | undefined, who: RegExp, next: string) {
  const context = await browser.newContext({ baseURL });
  const page = await context.newPage();
  await signInAs(page, who, next);
  return { context, page };
}

test("a customer reports a problem and staff answer, refund and resolve it", async ({ page, browser, baseURL }) => {
  const customer = await newCustomer(page);
  const booking = await bookAndPay(page, customer.token);

  // The customer opens their booking and reports the problem.
  await page.goto(`/sign-in?next=${encodeURIComponent(`/bookings/${booking.id}`)}`);
  await signInWithPassword(page, customer.email, customer.password);
  await expect(page.getByRole("heading", { level: 1, name: `Booking ${booking.reference}` })).toBeVisible();
  await page.getByRole("link", { name: "Report a problem" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Report a problem" })).toBeVisible();
  await expectNoAccessibilityViolations(page);

  const report = formWith(page, "Send report");
  await report.getByRole("button", { name: "Send report" }).click();
  await expect(report.getByLabel("What happened?")).toHaveAttribute("aria-invalid", "true");
  await report.getByLabel("What is it about?").selectOption("Quality");
  await report.getByLabel("What happened?").fill("The wheels were not cleaned at all.");
  await report.getByRole("button", { name: "Send report" }).click();
  await expect(statusMessage(page, "Thank you. Our support team has your report")).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: /^Report CS-/ })).toBeVisible();
  const caseId = new URL(page.url()).pathname.split("/").pop()!;
  await expectNoAccessibilityViolations(page);

  // Support sees it in the queue, takes it and writes to the customer. Support cannot refund.
  const support = await staffSession(browser, baseURL, /Sam Support/, "/admin/cases");
  await expect(support.page.getByRole("heading", { level: 1, name: "Support cases" })).toBeVisible();
  await support.page.goto(`/admin/cases/${caseId}`);
  await expect(support.page.getByRole("main")).toContainText("The wheels were not cleaned at all.");
  await expect(support.page.getByRole("main")).toContainText(customer.email);
  await support.page.getByRole("button", { name: "Take this case" }).click();
  await expect(statusMessage(support.page, "The case is yours now.")).toBeVisible();
  await expectNoAccessibilityViolations(support.page);
  const reply = formWith(support.page, "Add to case");
  await reply.getByLabel("Message").fill("We are sorry about that. We will refund part of the price.");
  await reply.getByRole("button", { name: "Add to case" }).click();
  await expect(statusMessage(support.page, "Reply sent.")).toBeVisible();
  await support.page.getByRole("link", { name: "Open the booking", exact: true }).click();
  await expect(support.page.getByRole("heading", { level: 1, name: `Booking ${booking.reference}` })).toBeVisible();
  await expect(support.page.getByRole("heading", { name: "Payment" })).toBeVisible();
  await expect(support.page.getByRole("button", { name: "Refund", exact: true })).toHaveCount(0);
  await support.context.close();

  // An admin refunds part of the price from the case, then resolves the case.
  const admin = await staffSession(browser, baseURL, /Avery Admin/, "/admin/cases");
  await admin.page.goto(`/admin/cases/${caseId}`);
  await admin.page.getByRole("link", { name: "Open the booking to refund or settle it" }).click();
  await expect(admin.page.getByRole("heading", { level: 1, name: `Booking ${booking.reference}` })).toBeVisible();
  const refund = formWith(admin.page, "Refund");
  await refund.getByRole("button", { name: "Refund", exact: true }).click();
  await expect(refund.getByLabel("Amount to refund")).toHaveAttribute("aria-invalid", "true");
  await refund.getByLabel("Amount to refund").fill("10");
  await refund.getByLabel("Reason").fill("Wheels were not cleaned.");
  await refund.getByRole("button", { name: "Refund", exact: true }).click();
  await expect(statusMessage(admin.page, "Refund issued.")).toBeVisible();
  await expect(admin.page.getByRole("region", { name: "Ledger table" })).toContainText("-$10.00");
  await expect(admin.page.getByRole("main")).toContainText("Refund issued");
  await expectNoAccessibilityViolations(admin.page);

  await admin.page.goto(`/admin/cases/${caseId}`);
  const resolve = formWith(admin.page, "Resolve case");
  await resolve.getByLabel("How did it end?").selectOption("Refunded");
  await resolve.getByLabel("What was decided").fill("We refunded $10.00 for the wheels.");
  await resolve.getByRole("button", { name: "Resolve case" }).click();
  await expect(statusMessage(admin.page, "Case resolved.")).toBeVisible();
  await expect(admin.page.getByRole("button", { name: "Resolve case" })).toHaveCount(0);
  await admin.context.close();

  // The customer sees the answer and the outcome, and the refund on the booking.
  await page.reload();
  const main = page.getByRole("main");
  await expect(main).toContainText("We are sorry about that. We will refund part of the price.");
  await expect(main).toContainText("We refunded $10.00 for the wheels.");
  await expect(main).toContainText("Resolved");
  await expect(page.getByRole("button", { name: "Send message" })).toHaveCount(0);
  await page.goto("/account/support");
  await expect(page.getByRole("link", { name: /^CS-.*The work was not what was agreed/ })).toBeVisible();
  await expectNoAccessibilityViolations(page);

  // They were told by email, without what was written.
  await expect(async () => {
    const messages: { subject: string }[] = await (await page.request.get(`${apiUrl}/v1/dev/mailbox?to=${encodeURIComponent(customer.email)}`)).json();
    const subjects = messages.map((message) => message.subject).join(" | ");
    expect(subjects).toMatch(/We received your report/);
    expect(subjects).toMatch(/Support replied to your report/);
    expect(subjects).toMatch(/Refund of 10\.00 USD/);
    expect(subjects).toMatch(/is resolved/);
  }).toPass({ timeout: 30_000 });
});

test("an admin checks the books, reads the audit log and finds any booking", async ({ page }) => {
  const customer = await newCustomer(page);
  const booking = await bookAndPay(page, customer.token);

  await signInAs(page, /Avery Admin/, "/admin");
  await expect(page.getByRole("heading", { name: "Needs attention" })).toBeVisible();
  const sections = page.getByRole("navigation", { name: "Admin console sections" }).filter({ visible: true });
  await expect(sections.getByRole("link", { name: "Providers" })).toHaveAttribute("aria-current", "page");

  // Any booking is found by its reference.
  await sections.getByRole("link", { name: "Bookings" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Bookings" })).toBeVisible();
  const search = page.getByRole("search").filter({ visible: true });
  await search.getByLabel("Find a booking").fill(booking.reference);
  await search.getByRole("button", { name: "Search" }).click();
  const row = page.getByRole("row").filter({ has: page.getByRole("link", { name: booking.reference }) });
  await expect(row).toContainText("Erin Example");
  await expectNoAccessibilityViolations(page);
  await row.getByRole("link", { name: booking.reference }).click();
  await expect(page.getByRole("main")).toContainText(customer.email);
  await expect(page.getByRole("main")).toContainText("Booking created");

  // The books are checked on demand, and that is recorded.
  await page.goto("/admin/payments");
  await page.getByRole("button", { name: "Check the books now" }).click();
  await expect(statusMessage(page, "The books were checked just now.")).toBeVisible();
  await expect(page.getByRole("main")).toContainText(/\d+ payments checked/);
  await expectNoAccessibilityViolations(page);

  await page.goto("/admin/audit?kind=payments.");
  await expect(page.getByRole("rowheader", { name: "Reconciliation run" }).first()).toBeVisible();
  await expect(page.getByRole("row").filter({ hasText: "Reconciliation run" }).first()).toContainText("Avery Admin");
  await expectNoAccessibilityViolations(page);

  // The other sections load for staff.
  await page.goto("/admin/requests");
  await expect(page.getByRole("heading", { level: 1, name: "Customer requests" })).toBeVisible();
  await page.goto("/admin/system");
  await expect(page.getByRole("listitem").filter({ hasText: "Customer requests" })).toContainText("On");
  await expectNoAccessibilityViolations(page);
  await page.goto("/admin/bookings?view=attention");
  await expect(page.getByRole("heading", { level: 1, name: "Bookings" })).toBeVisible();
});

test("the admin console is closed to customers", async ({ page }) => {
  const customer = await newCustomer(page);
  await page.goto(`/sign-in?next=${encodeURIComponent("/admin/bookings")}`);
  await signInWithPassword(page, customer.email, customer.password);
  for (const path of ["/admin/bookings", "/admin/cases", "/admin/payments", "/admin/requests", "/admin/audit", "/admin/system"]) {
    if (path !== "/admin/bookings") await page.goto(path);
    await expect(page.getByRole("heading", { name: "You don't have access to the admin console" }).filter({ visible: true })).toBeVisible();
  }
});
