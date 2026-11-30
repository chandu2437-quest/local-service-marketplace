import AxeBuilder from "@axe-core/playwright";
import { expect, type Page } from "@playwright/test";
import { createHmac } from "node:crypto";

export const samplePassword = "Sample-accounts-only-2026";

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
