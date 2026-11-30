import { expect, test } from "@playwright/test";
import { authenticatorCode, expectNoAccessibilityViolations } from "./support";

const password = "correct horse battery staple";
const newEmail = () => `e2e-${Date.now()}-${Math.random().toString(36).slice(2, 8)}@test.example`;

async function registerNewAccount(page: import("@playwright/test").Page, email: string) {
  await page.goto("/register");
  await page.getByLabel("Your name").fill("Erin Example");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Create account" }).click();
  await expect(page).toHaveURL("/account");
  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
}

test("a visitor creates an account and is signed in as a customer", async ({ page }) => {
  const email = newEmail();
  await registerNewAccount(page, email);
  await expect(page.getByText(email)).toBeVisible();
  await expect(page.getByText("You are not part of a business yet.")).toBeVisible();
  await expect(page.getByText("Two-step sign-in is off for this session.")).toBeVisible();
});

test("registration explains what is wrong next to each field", async ({ page }) => {
  await page.goto("/register");
  await expectNoAccessibilityViolations(page);
  await page.getByLabel("Your name").fill("Erin Example");
  await page.getByLabel("Email").fill("not-an-email");
  await page.getByLabel("Password").fill("short");
  await page.getByRole("button", { name: "Create account" }).click();

  await expect(page.getByLabel("Email")).toHaveAttribute("aria-invalid", "true");
  await expect(page.getByText("Enter a valid email address.")).toBeVisible();
  // What was typed is kept, except the password.
  await expect(page.getByLabel("Your name")).toHaveValue("Erin Example");
  await expect(page.getByLabel("Password")).toHaveValue("");
  await expect(page).toHaveURL(/\/register/);
  await expectNoAccessibilityViolations(page);
});

test("a failed sign-in shows one generic message and keeps the email", async ({ page }) => {
  // An address nobody registered: repeated failures on a shared sample account would lock it.
  const email = newEmail();
  await page.goto("/sign-in");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill("definitely not the password");
  await page.getByRole("button", { name: "Sign in", exact: true }).click();

  await expect(page.getByRole("alert").filter({ hasText: "Email or password is incorrect." })).toBeVisible();
  await expect(page.getByLabel("Email")).toHaveValue(email);
  await expect(page).toHaveURL(/\/sign-in/);
});

test("turning on two-step sign-in then requires a code at every sign-in", async ({ page }) => {
  const email = newEmail();
  await registerNewAccount(page, email);

  await page.getByRole("link", { name: "Two-step sign-in" }).click();
  await expect(page.getByRole("heading", { name: "Set up your authenticator app" })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  const key = (await page.locator("code").first().innerText()).replace(/\s/g, "");

  // A wrong code is rejected and the setup key stays the same.
  await page.getByLabel("Authenticator code").fill("000000");
  await page.getByRole("button", { name: "Turn on two-step sign-in" }).click();
  await expect(page.getByText("That code is not correct.")).toBeVisible();
  expect((await page.locator("code").first().innerText()).replace(/\s/g, "")).toBe(key);

  await page.getByLabel("Authenticator code").fill(authenticatorCode(key));
  await page.getByRole("button", { name: "Turn on two-step sign-in" }).click();
  await expect(page).toHaveURL(/\/sign-in/);
  await expect(page.getByRole("status").filter({ hasText: "Two-step sign-in is on." })).toBeVisible();

  // Password alone now leads to the code step. Next.js keeps the registration page mounted but
  // hidden, with its own Email and Password fields, so look inside the form that is on screen.
  const signInForm = page.locator("form").filter({ has: page.getByRole("button", { name: "Sign in", exact: true }) });
  await signInForm.getByLabel("Email").fill(email);
  await signInForm.getByLabel("Password").fill(password);
  await signInForm.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(signInForm.getByLabel("Authenticator code")).toBeVisible();
  await signInForm.getByLabel("Password").fill(password);
  await signInForm.getByLabel("Authenticator code").fill(authenticatorCode(key));
  await signInForm.getByRole("button", { name: "Sign in", exact: true }).click();

  await expect(page).toHaveURL("/account");
  await expect(page.getByText("Two-step sign-in is on for this session.")).toBeVisible();
});
