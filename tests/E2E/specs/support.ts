import AxeBuilder from "@axe-core/playwright";
import { expect, type Page } from "@playwright/test";
import { createHmac } from "node:crypto";

export const samplePassword = "Sample-accounts-only-2026";
export const apiUrl = `http://localhost:${process.env.E2E_API_PORT ?? "5180"}`;

export const uniqueEmail = () => `e2e-${Date.now().toString(36)}${Math.random().toString(36).slice(2, 8)}@test.example`;

/**
 * The form that is on screen. Next.js keeps earlier pages mounted but hidden, so several
 * pages can each have an "Email" field; role queries (the button) only match visible ones.
 */
export const formWith = (page: Page, button: string | RegExp) =>
  page.locator("form").filter({ has: page.getByRole("button", { name: button, exact: typeof button === "string" }) });

/** The newest 6-digit code the sandbox mailbox holds for an address, optionally from an email with a given subject. */
export async function latestEmailCode(page: Page, email: string, subject?: RegExp): Promise<string> {
  let code = "";
  await expect(async () => {
    const response = await page.request.get(`${apiUrl}/v1/dev/mailbox?to=${encodeURIComponent(email)}`);
    const messages: { subject: string; textBody: string }[] = await response.json();
    const message = messages.find((m) => !subject || subject.test(m.subject));
    code = /\b\d{6}\b/.exec(message?.textBody ?? "")?.[0] ?? "";
    expect(code, `an emailed code for ${email}`).not.toBe("");
  }).toPass();
  return code;
}

/** Fills in the sign-in form that is on screen and submits it. */
export async function signInWithPassword(page: Page, email: string, password: string, code?: string) {
  const form = formWith(page, "Sign in");
  await form.getByLabel("Email").fill(email);
  await form.getByLabel("Password", { exact: true }).fill(password);
  if (code) await form.getByLabel(/code/i).fill(code);
  await form.getByRole("button", { name: "Sign in", exact: true }).click();
}

/**
 * Registers through the form, confirms the email with the emailed code and signs in.
 * Ends on the account page.
 */
export async function registerNewAccount(page: Page, options: { email?: string; password?: string; displayName?: string } = {}) {
  const email = options.email ?? uniqueEmail();
  const password = options.password ?? "correct horse battery staple";
  await page.goto("/register");
  const registration = formWith(page, "Create account");
  await registration.getByLabel("Your name").fill(options.displayName ?? "Erin Example");
  await registration.getByLabel("Email").fill(email);
  await registration.getByLabel("Password", { exact: true }).fill(password);
  await registration.getByLabel("Confirm password", { exact: true }).fill(password);
  await registration.getByRole("button", { name: "Create account" }).click();

  await expect(page.getByRole("heading", { level: 1, name: "Confirm your email" })).toBeVisible();
  const confirmation = formWith(page, "Confirm email");
  await confirmation.getByLabel("Confirmation code").fill(await latestEmailCode(page, email, /Confirm your email/));
  await confirmation.getByRole("button", { name: "Confirm email" }).click();

  await expect(page.getByRole("status").filter({ hasText: "Your email is confirmed." })).toBeVisible();
  await signInWithPassword(page, email, password);
  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
  return { email, password };
}

/** Chooses a sample account (which fills in the form) and submits the real sign-in form. */
export async function submitSampleSignIn(page: Page, name: string | RegExp) {
  // Retry the click until the page is interactive and the form is actually filled.
  await expect(async () => {
    await page.getByRole("button", { name }).click();
    await expect(page.getByLabel("Email")).not.toHaveValue("", { timeout: 1_000 });
  }).toPass();
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
}

/** Signs in a fictional sample user by the name shown on the sign-in page. */
export async function signInAs(page: Page, name: string | RegExp, next = "/account") {
  await page.goto(`/sign-in?next=${encodeURIComponent(next)}`);
  await submitSampleSignIn(page, name);
  await page.waitForURL((url) => url.pathname === next);
}

/** Fails on any WCAG 2.2 A/AA violation axe can detect automatically. */
export async function expectNoAccessibilityViolations(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
}

/** What an authenticator app computes: an RFC 6238 code (SHA-1, 30 seconds, 6 digits). */
export function authenticatorCode(base32Key: string, at = Date.now()): string {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  const bytes: number[] = [];
  let buffer = 0;
  let bits = 0;
  for (const char of base32Key.replace(/\s|=/g, "").toUpperCase()) {
    buffer = (buffer << 5) | alphabet.indexOf(char);
    bits += 5;
    if (bits >= 8) {
      bits -= 8;
      bytes.push((buffer >> bits) & 0xff);
      buffer &= (1 << bits) - 1;
    }
  }
  const counter = Buffer.alloc(8);
  counter.writeBigInt64BE(BigInt(Math.floor(at / 30_000)));
  const hash = createHmac("sha1", Buffer.from(bytes)).update(counter).digest();
  const offset = hash[hash.length - 1] & 0x0f;
  return ((hash.readInt32BE(offset) & 0x7fffffff) % 1_000_000).toString().padStart(6, "0");
}

/** Registers a throwaway customer through the API and returns their access token, for setting up data a test needs. */
export async function newCustomerToken(page: Page): Promise<string> {
  const email = uniqueEmail();
  const password = "correct horse battery staple";
  const post = async (path: string, data: unknown) => {
    const response = await page.request.post(`${apiUrl}${path}`, { data });
    expect(response.ok(), `${path} -> ${response.status()}`).toBe(true);
    return response;
  };
  await post("/v1/auth/register", { email, password, displayName: "Erin Example" });
  await post("/v1/auth/email/confirm", { email, code: await latestEmailCode(page, email) });
  return (await (await post("/v1/auth/sign-in", { email, password })).json()).accessToken;
}
