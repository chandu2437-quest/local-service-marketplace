import "server-only";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { featureFlags } from "@/config/env";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

/** Whether customer requests are switched on for this deployment. */
export const requestsEnabled = (): boolean => featureFlags().customerRequests;

/**
 * Pages of the feature answer "not found" while it is switched off. Decided per visit,
 * not when the page shell is built.
 */
export async function requireRequestsEnabled(): Promise<void> {
  await connection();
  if (!requestsEnabled()) notFound();
}

export async function listMyRequests(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/requests"));
}

/** A request as the consumer who made it sees it, or null when it is not theirs. */
export async function getRequest(requestId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    return await unwrap(marketplaceApi(token).GET("/v1/requests/{requestId}", { params: { path: { requestId } } }));
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) return null;
    throw error;
  }
}

/** Requests a business was invited to and can still answer, plus those it made an offer on. */
export async function listOpportunities(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/opportunities", { params: { path: { providerId } } }));
}

export async function getOpportunity(providerId: string, requestId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(
    marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/opportunities/{requestId}", { params: { path: { providerId, requestId } } }),
  );
}
