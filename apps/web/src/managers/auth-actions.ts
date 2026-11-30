"use server";

import { redirect } from "next/navigation";
import { safeNextPath } from "@/business-objects/navigation";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { clearSession, readSession, writeSession } from "@/external-services/session-cookie";

export type FormState = {
  error?: string;
  fieldErrors?: Record<string, string[]>;
  /** Values to keep in the form after a failed attempt. Never includes the password. */
  values?: Record<string, string>;
  /** The password was accepted and an authenticator code is now needed. */
  needsCode?: boolean;
};

const text = (formData: FormData, name: string) => String(formData.get(name) ?? "");

function failure(error: unknown, values: Record<string, string>): FormState {
  if (error instanceof ApiError) return { error: error.fieldErrors ? undefined : error.message, fieldErrors: error.fieldErrors, values };
  return { error: "Something went wrong. Please try again.", values };
}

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
    if (error instanceof ApiError && error.code === "auth.mfa_required") return { needsCode: true, values };
    return { ...failure(error, values), needsCode: code.length > 0 };
  }
  redirect(next);
}

export async function register(_previous: FormState, formData: FormData): Promise<FormState> {
  const values = { email: text(formData, "email").trim(), displayName: text(formData, "displayName").trim() };
  const next = safeNextPath(text(formData, "next"));
  try {
    const token = await unwrap(
      marketplaceApi().POST("/v1/auth/register", { body: { ...values, password: text(formData, "password") } }),
    );
    await writeSession({ accessToken: token.accessToken, expiresAt: token.expiresAtUtc });
  } catch (error) {
    return failure(error, values);
  }
  redirect(next);
}

/** Confirms the authenticator code. The person then signs in again so the session reflects two-step sign-in. */
export async function completeMfaEnrollment(_previous: FormState, formData: FormData): Promise<FormState> {
  const session = await readSession();
  if (!session) redirect("/sign-in?next=/account/security");
  try {
    await unwrap(
      marketplaceApi(session.accessToken).POST("/v1/auth/mfa/enrollment/complete", { body: { code: text(formData, "code").trim() } }),
    );
  } catch (error) {
    return failure(error, {});
  }
  await clearSession();
  redirect("/sign-in?next=/account&notice=two-step-on");
}

export async function signOut(): Promise<void> {
  await clearSession();
  redirect("/");
}
