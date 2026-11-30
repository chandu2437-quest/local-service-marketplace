import { expect, test, type Page } from "@playwright/test";
import {
  authenticatorCode,
  expectNoAccessibilityViolations,
  formWith,
  latestEmailCode,
  registerNewAccount,
  signInWithPassword,
  uniqueEmail,
} from "./support";

const password = "correct horse battery staple";
const status = (page: Page, text: string | RegExp) => page.getByRole("status").filter({ hasText: text });

/** Reads the recovery codes shown once, then acknowledges them. Ends on the sign-in page. */
async function saveRecoveryCodes(page: Page): Promise<string[]> {
  await expect(page.getByRole("heading", { level: 1, name: "Save your recovery codes" })).toBeVisible();
  // The heading is part of the instant page shell; the codes stream in after it.
  const items = page.getByRole("list", { name: "Recovery codes" }).getByRole("listitem");
  await expect(items).toHaveCount(8);
  const codes = await items.allInnerTexts();
  await expectNoAccessibilityViolations(page);
  await page.getByRole("button", { name: "I have saved these codes" }).click();
  await expect(status(page, "Two-step sign-in is on.")).toBeVisible();
  return codes;
}

test("a visitor registers, confirms their email and signs in as a customer", async ({ page }) => {
  const email = uniqueEmail();
  await page.goto("/register");
  const registration = formWith(page, "Create account");
  await registration.getByLabel("Your name").fill("Erin Example");
  await registration.getByLabel("Email").fill(email);
  await registration.getByLabel("Password", { exact: true }).fill(password);
  await registration.getByLabel("Confirm password", { exact: true }).fill(password);
  await registration.getByRole("button", { name: "Create account" }).click();

  // Registering does not sign anyone in: the email must be confirmed first.
  await expect(page.getByRole("heading", { level: 1, name: "Confirm your email" })).toBeVisible();
  await expect(status(page, `We sent a code to ${email}.`)).toBeVisible();
  await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible();
  await expectNoAccessibilityViolations(page);

  // A wrong code is explained next to the field.
  const confirmation = formWith(page, "Confirm email");
  const real = await latestEmailCode(page, email);
  await confirmation.getByLabel("Confirmation code").fill(real === "000000" ? "111111" : "000000");
  await confirmation.getByRole("button", { name: "Confirm email" }).click();
  await expect(confirmation.getByLabel("Confirmation code")).toHaveAttribute("aria-invalid", "true");

  await confirmation.getByLabel("Confirmation code").fill(real);
  await confirmation.getByRole("button", { name: "Confirm email" }).click();
  await expect(status(page, "Your email is confirmed.")).toBeVisible();

  await signInWithPassword(page, email, password);
  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: email })).toBeVisible();
});

test("signing in before confirming leads to the confirmation step with a fresh code", async ({ page }) => {
  const email = uniqueEmail();
  await page.goto("/register");
  const registration = formWith(page, "Create account");
  await registration.getByLabel("Your name").fill("Erin Example");
  await registration.getByLabel("Email").fill(email);
  await registration.getByLabel("Password", { exact: true }).fill(password);
  await registration.getByLabel("Confirm password", { exact: true }).fill(password);
  await registration.getByRole("button", { name: "Create account" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Confirm your email" })).toBeVisible();

  await page.goto("/sign-in");
  await signInWithPassword(page, email, password);
  await expect(page).toHaveURL(/\/confirm-email/);
  await expect(page.getByRole("heading", { level: 1, name: "Confirm your email" })).toBeVisible();

  // Asking for another code confirms without saying whether the address is registered.
  await page.getByRole("button", { name: "Send a new code" }).click();
  await expect(status(page, "we sent a new code")).toBeVisible();

  // The sandbox mailbox, linked from the page in the local preview, shows the emails.
  const mailbox = await page.context().newPage();
  await mailbox.goto(`/dev/mailbox?to=${encodeURIComponent(email)}`);
  await expect(mailbox.getByRole("heading", { level: 2, name: /Confirm your email/ }).first()).toBeVisible();
  await expectNoAccessibilityViolations(mailbox);
});

test("sign-up checks each field as you go and explains what is wrong", async ({ page }) => {
  await page.goto("/register");
  await expectNoAccessibilityViolations(page);
  const form = formWith(page, "Create account");
  const name = form.getByLabel("Your name");
  const email = form.getByLabel("Email");
  const passwordField = form.getByLabel("Password", { exact: true });
  const confirm = form.getByLabel("Confirm password", { exact: true });

  // Submitting an empty form names every problem and moves to the first one, without leaving the page.
  await form.getByRole("button", { name: "Create account" }).click();
  for (const field of [name, email, passwordField, confirm]) await expect(field).toHaveAttribute("aria-invalid", "true");
  await expect(name).toBeFocused();
  await expect(form.getByText("Enter your name.")).toBeVisible();

  // Problems appear when a field is left, and clear as soon as it is fixed.
  await name.fill("Erin Example");
  await email.fill("not-an-email");
  await passwordField.fill("short");
  await confirm.fill("different");
  await confirm.blur();
  await expect(name).not.toHaveAttribute("aria-invalid", "true");
  await expect(form.getByText("Enter a valid email address, for example name@example.com.")).toBeVisible();
  await expect(form.getByText("Use at least 12 characters.")).toBeVisible();
  await expect(form.getByText("The two passwords do not match.")).toBeVisible();
  await expectNoAccessibilityViolations(page);

  await email.fill(uniqueEmail());
  await passwordField.fill("erin-example-is-my-name");
  await expect(form.getByText("Do not use your name or email address in your password.")).toBeVisible();

  // The show button reveals what was typed.
  await expect(passwordField).toHaveAttribute("type", "password");
  await form.getByRole("button", { name: "Show password", exact: true }).click();
  await expect(passwordField).toHaveAttribute("type", "text");
  await form.getByRole("button", { name: "Hide password", exact: true }).click();

  // A common password passes the instant checks but is refused by the server, next to the field.
  await passwordField.fill("password1234");
  await confirm.fill("password1234");
  await form.getByRole("button", { name: "Create account" }).click();
  await expect(form.getByText(/Choose a password that is harder to guess/)).toBeVisible();
  await expect(passwordField).toHaveAttribute("aria-invalid", "true");
  await expect(page).toHaveURL(/\/register/);
});

test("signing up with an email that already has an account says so and points to sign in", async ({ page }) => {
  await page.goto("/register");
  const form = formWith(page, "Create account");
  await form.getByLabel("Your name").fill("Erin Example");
  await form.getByLabel("Email").fill("consumer@sandbox.example");
  await form.getByLabel("Password", { exact: true }).fill(password);
  await form.getByLabel("Confirm password", { exact: true }).fill(password);
  await form.getByRole("button", { name: "Create account" }).click();
  await expect(form.getByText("An account with this email already exists. Sign in instead, or use a different email.")).toBeVisible();
});

test("sign-in names the empty fields before contacting the server", async ({ page }) => {
  await page.goto("/sign-in");
  const form = formWith(page, "Sign in");
  await expect(form.getByLabel("Email")).toBeVisible();
  await form.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(form.getByText("Enter your email address.")).toBeVisible();
  await expect(form.getByText("Enter your password.")).toBeVisible();
  await expect(form.getByLabel("Email")).toBeFocused();
  // No "incorrect" message for an empty form: the server was never asked.
  await expect(page.getByRole("alert").filter({ hasText: "Email or password is incorrect." })).toHaveCount(0);
  await expect(page).toHaveURL(/\/sign-in$/);
});

test("a failed sign-in shows one generic message and keeps the email", async ({ page }) => {
  // An address nobody registered: repeated failures on a shared sample account would lock it.
  const email = uniqueEmail();
  await page.goto("/sign-in");
  await signInWithPassword(page, email, "definitely not the password");

  await expect(page.getByRole("alert").filter({ hasText: "Email or password is incorrect." })).toBeVisible();
  await expect(formWith(page, "Sign in").getByLabel("Email")).toHaveValue(email);
  await expect(page).toHaveURL(/\/sign-in/);
});

test("two-step sign-in with an authenticator app, recovery codes, and turning it off", async ({ page }) => {
  const { email } = await registerNewAccount(page, { password });

  await page.getByRole("link", { name: "Two-step sign-in" }).click();
  await expect(page.getByRole("heading", { name: "Use an authenticator app" })).toBeVisible();
  await expect(page.getByRole("img", { name: "QR code to add this account to an authenticator app" })).toBeVisible();
  await expectNoAccessibilityViolations(page);
  const readKey = async () => (await page.getByTestId("setup-key").innerText()).replace(/\s/g, "");
  const key = await readKey();

  // A wrong code is rejected and the setup key stays the same.
  const setup = formWith(page, "Turn on two-step sign-in");
  await setup.getByLabel("Authenticator code").fill("000000");
  await setup.getByRole("button", { name: "Turn on two-step sign-in" }).click();
  await expect(setup.getByLabel("Authenticator code")).toHaveAttribute("aria-invalid", "true");
  expect(await readKey()).toBe(key);

  await setup.getByLabel("Authenticator code").fill(authenticatorCode(key));
  await setup.getByRole("button", { name: "Turn on two-step sign-in" }).click();
  const recoveryCodes = await saveRecoveryCodes(page);

  // Password alone now leads to the code step; a recovery code works in place of the app.
  await signInWithPassword(page, email, password);
  const signIn = formWith(page, "Sign in");
  await expect(signIn.getByLabel("Authenticator code")).toBeVisible();
  await signIn.getByLabel("Password", { exact: true }).fill(password);
  await signIn.getByLabel("Authenticator code").fill(recoveryCodes[0]);
  await signIn.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
  await expect(page.getByRole("listitem").filter({ hasText: "Two-step sign-in is on for this session." })).toBeVisible();

  // Settings show the method and that one recovery code has been used.
  await page.getByRole("link", { name: "Two-step sign-in" }).click();
  await expect(page.getByRole("definition").filter({ hasText: "A code from your authenticator app" })).toBeVisible();
  await expect(page.getByRole("definition").filter({ hasText: "7 of 8" })).toBeVisible();
  await expectNoAccessibilityViolations(page);

  // Turning it off needs the password and a current code.
  const turnOff = formWith(page, "Turn off two-step sign-in");
  await turnOff.getByLabel("Password", { exact: true }).fill(password);
  await turnOff.getByLabel("Code").fill(authenticatorCode(key));
  await turnOff.getByRole("button", { name: "Turn off two-step sign-in" }).click();
  await expect(status(page, "Two-step sign-in is off.")).toBeVisible();
  await signInWithPassword(page, email, password);
  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
  await expect(page.getByRole("listitem").filter({ hasText: "Two-step sign-in is off for this session." })).toBeVisible();
});

test("two-step sign-in with emailed codes", async ({ page }) => {
  const { email } = await registerNewAccount(page, { password });
  await page.getByRole("link", { name: "Two-step sign-in" }).click();
  await expect(page.getByRole("heading", { name: "Get codes by email" })).toBeVisible();

  await page.getByRole("button", { name: "Email me a code" }).click();
  await expect(status(page, `We sent a code to ${email}.`)).toBeVisible();
  const setup = formWith(page, "Turn on two-step sign-in").filter({ has: page.getByLabel("Code from your email") });
  await setup.getByLabel("Code from your email").fill(await latestEmailCode(page, email, /Turn on two-step/));
  await setup.getByRole("button", { name: "Turn on two-step sign-in" }).click();
  await saveRecoveryCodes(page);

  // The password step emails a code and asks for it.
  await signInWithPassword(page, email, password);
  const signIn = formWith(page, "Sign in");
  await expect(signIn.getByLabel("Code from your email")).toBeVisible();
  await expect(status(page, `We sent a code to ${email}.`)).toBeVisible();
  await signIn.getByLabel("Password", { exact: true }).fill(password);
  await signIn.getByLabel("Code from your email").fill(await latestEmailCode(page, email, /Your sign-in code/));
  await signIn.getByRole("button", { name: "Sign in", exact: true }).click();

  await expect(page.getByRole("heading", { level: 1, name: "Your account" })).toBeVisible();
  await page.getByRole("link", { name: "Two-step sign-in" }).click();
  await expect(page.getByRole("definition").filter({ hasText: `A code emailed to ${email}` })).toBeVisible();
});
