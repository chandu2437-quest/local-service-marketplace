"use server";

import { redirect } from "next/navigation";
import { safeNextPath } from "@/business-objects/navigation";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { clearFlash, clearSession, readSession, writeFlash, writeSession } from "@/external-services/session-cookie";

export type TwoStepMethod = "authenticator" | "email";

export type FormState = {
  error?: string;
  fieldErrors?: Record<string, string[]>;
  /** Values to keep in the form after a failed attempt. Never includes the password. */
  values?: Record<string, string>;
  /** The password was accepted and a second-step code is now needed. */
  needsCode?: boolean;
  /** How the second-step code reaches the person. */
  codeMethod?: TwoStepMethod;
  /** A code was just emailed. */
  codeSent?: boolean;
};

const text = (formData: FormData, name: string) => String(formData.get(name) ?? "");
const securityPath = "/account/security";

function failure(error: unknown, values: Record<string, string> = {}): FormState {
  if (error instanceof ApiError) return { error: error.fieldErrors ? undefined : error.message, fieldErrors: error.fieldErrors, values };
  return { error: "Something went wrong. Please try again.", values };
}

function method(value: unknown): TwoStepMethod {
  return value === "email" ? "email" : "authenticator";
}

async function requireToken(): Promise<string> {
  const session = await readSession();
  if (!session) redirect(`/sign-in?next=${encodeURIComponent(securityPath)}`);
  return session.accessToken;
}

// ---- Sign in, register, confirm email ------------------------------------------------------

export async function signIn(_previous: FormState, formData: FormData): Promise<FormState> {
  const email = text(formData, "email").trim();
  const code = text(formData, "code").trim();
  const next = safeNextPath(text(formData, "next"));
  const values = { email };
  try {
    const token = await unwrap(
      marketplaceApi().POST("/v1/auth/sign-in", {
        body: { email, password: text(formData, "password"), twoFactorCode: code || null },
      }),
    );
    await writeSession({ accessToken: token.accessToken, expiresAt: token.expiresAtUtc });
  } catch (error) {
    if (error instanceof ApiError && error.code === "auth.email_not_confirmed")
      redirect(`/confirm-email?email=${encodeURIComponent(email)}&sent=1&next=${encodeURIComponent(next)}`);
    if (error instanceof ApiError && error.code === "auth.mfa_required") {
      const codeMethod = method(error.details.method);
      return { needsCode: true, codeMethod, codeSent: codeMethod === "email", values };
    }
    // A wrong code keeps the person on the code step.
    return { ...failure(error, values), needsCode: code.length > 0, codeMethod: method(text(formData, "codeMethod")) };
  }
  redirect(next);
}

export async function register(_previous: FormState, formData: FormData): Promise<FormState> {
  const values = { email: text(formData, "email").trim(), displayName: text(formData, "displayName").trim() };
  const next = safeNextPath(text(formData, "next"));
  // The API never sees the confirmation, so the match is checked here as well as in the browser.
  if (formData.has("confirmPassword") && text(formData, "confirmPassword") !== text(formData, "password"))
    return { fieldErrors: { confirmPassword: ["The two passwords do not match."] }, values };
  let email: string;
  try {
    const outcome = await unwrap(
      marketplaceApi().POST("/v1/auth/register", { body: { ...values, password: text(formData, "password") } }),
    );
    email = outcome.email;
  } catch (error) {
    return failure(error, values);
  }
  redirect(`/confirm-email?email=${encodeURIComponent(email)}&sent=1&next=${encodeURIComponent(next)}`);
}

export async function confirmEmail(_previous: FormState, formData: FormData): Promise<FormState> {
  const email = text(formData, "email").trim();
  const next = safeNextPath(text(formData, "next"));
  try {
    await unwrap(marketplaceApi().POST("/v1/auth/email/confirm", { body: { email, code: text(formData, "code").trim() } }));
  } catch (error) {
    return failure(error, { email });
  }
  redirect(`/sign-in?notice=email-confirmed&next=${encodeURIComponent(next)}`);
}

/** Always reports success, like the API, so it cannot be used to check which emails are registered. */
export async function resendEmailConfirmation(_previous: FormState, formData: FormData): Promise<FormState> {
  const email = text(formData, "email").trim();
  try {
    await unwrap(marketplaceApi().POST("/v1/auth/email/resend", { body: { email } }));
  } catch (error) {
    return failure(error, { email });
  }
  return { codeSent: true, values: { email } };
}

// ---- Two-step sign-in ------------------------------------------------------------------------

/** Emails the code that turns two-step sign-in on with the email method. */
export async function startEmailEnrollment(): Promise<FormState> {
  const token = await requireToken();
  try {
    await unwrap(marketplaceApi(token).POST("/v1/auth/mfa/email"));
  } catch (error) {
    return failure(error);
  }
  return { codeSent: true };
}

/**
 * Confirms the code and turns two-step sign-in on. The recovery codes are shown once on
 * the next page; they travel there in an encrypted, short-lived cookie.
 */
export async function completeEnrollment(_previous: FormState, formData: FormData): Promise<FormState> {
  const token = await requireToken();
  const byEmail = method(text(formData, "method")) === "email";
  const body = { code: text(formData, "code").trim() };
  try {
    const api = marketplaceApi(token);
    const result = await unwrap(
      byEmail ? api.POST("/v1/auth/mfa/email/complete", { body }) : api.POST("/v1/auth/mfa/enrollment/complete", { body }),
    );
    await writeFlash({ recoveryCodes: result.codes });
  } catch (error) {
    return { ...failure(error), codeSent: byEmail };
  }
  redirect(`${securityPath}/recovery-codes`);
}

/** After the recovery codes are saved: sign in again so the session reflects two-step sign-in. */
export async function acknowledgeRecoveryCodes(): Promise<void> {
  await clearFlash();
  await clearSession();
  redirect("/sign-in?next=/account&notice=two-step-on");
}

/** Emails a current code to someone whose second step is email, so they can change the setting. */
export async function sendSecurityCode(): Promise<FormState> {
  const token = await requireToken();
  try {
    await unwrap(marketplaceApi(token).POST("/v1/auth/mfa/email/code"));
  } catch (error) {
    return failure(error);
  }
  return { codeSent: true };
}

export async function disableTwoStep(_previous: FormState, formData: FormData): Promise<FormState> {
  const token = await requireToken();
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/auth/mfa/disable", {
        body: { password: text(formData, "password"), code: text(formData, "code").trim() },
      }),
    );
  } catch (error) {
    return failure(error);
  }
  await clearSession();
  redirect("/sign-in?next=/account&notice=two-step-off");
}

export async function signOut(): Promise<void> {
  await clearSession();
  redirect("/");
}
