import "server-only";
import QRCode from "qrcode";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { readFlash } from "@/external-services/session-cookie";
import { requireAccessToken } from "@/managers/auth-manager";

/** Fictional sample accounts, available only where the API enables them (local development). */
export async function listDemoAccounts() {
  try {
    return await unwrap(marketplaceApi().GET("/v1/auth/demo-accounts"));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}

/** Whether two-step sign-in is on, how, and how many recovery codes are left. */
export async function getTwoStepStatus(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/auth/mfa"));
}

/** Starts authenticator setup: the key to type and a QR code to scan. Null when two-step sign-in is already on. */
export async function beginAuthenticatorSetup(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    const enrollment = await unwrap(marketplaceApi(token).POST("/v1/auth/mfa/enrollment"));
    const qrSvg = await QRCode.toString(enrollment.authenticatorUri, { type: "svg", margin: 1, errorCorrectionLevel: "M" });
    return { ...enrollment, qrDataUri: `data:image/svg+xml;base64,${Buffer.from(qrSvg).toString("base64")}` };
  } catch (error) {
    if (error instanceof ApiError && error.status === 409) return null;
    throw error;
  }
}

/** Recovery codes waiting to be shown once after turning two-step sign-in on. */
export async function pendingRecoveryCodes(): Promise<string[] | null> {
  return (await readFlash<{ recoveryCodes?: string[] }>())?.recoveryCodes ?? null;
}

/** Emails the sandbox adapter stored for an address. Null where the mailbox does not exist (outside development). */
export async function listSandboxEmails(to: string) {
  try {
    return await unwrap(marketplaceApi().GET("/v1/dev/mailbox", { params: { query: { to } } }));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}
