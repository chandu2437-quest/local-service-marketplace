import "server-only";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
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

/** Starts authenticator enrolment. Returns null when two-step sign-in is already on. */
export async function beginMfaEnrollment(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    return await unwrap(marketplaceApi(token).POST("/v1/auth/mfa/enrollment"));
  } catch (error) {
    if (error instanceof ApiError && error.status === 409) return null;
    throw error;
  }
}
