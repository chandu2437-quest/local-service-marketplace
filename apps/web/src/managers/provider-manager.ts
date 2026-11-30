import "server-only";
import { cache } from "react";
import { connection } from "next/server";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

export async function listMyProviders(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations"));
}

/** The kinds of business that can be created (individual, organization, ...). Data, not code. */
export async function listProviderTypes() {
  await connection();
  return unwrap(marketplaceApi().GET("/v1/provider-types"));
}

/** A business as its members see it. Deduplicated within one request. */
export const getProviderWorkspace = cache(async (providerId: string, returnTo: string) => {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}", { params: { path: { providerId } } }));
});

/** Onboarding checklist. Owners only: returns null for members the API does not allow to manage onboarding. */
export async function getProviderOnboarding(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    return await unwrap(
      marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/onboarding", { params: { path: { providerId } } }),
    );
  } catch (error) {
    if (error instanceof ApiError && error.status === 403) return null;
    throw error;
  }
}

export async function listProviderServices(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/services", { params: { path: { providerId } } }));
}

export async function getProviderService(serviceId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/services/{serviceId}", { params: { path: { serviceId } } }));
}

/**
 * Public storefront profile, or null when there is no active provider at that address.
 * The API answers an old address with the provider's current one. Deduplicated within one request.
 */
export const getPublicProvider = cache(async (slug: string) => {
  await connection();
  try {
    return await unwrap(marketplaceApi().GET("/v1/providers/{slug}", { params: { path: { slug } } }));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
});

/** The published service menu of an active provider. */
export async function listPublicServices(slug: string) {
  await connection();
  return unwrap(marketplaceApi().GET("/v1/providers/{slug}/services", { params: { path: { slug } } }));
}
