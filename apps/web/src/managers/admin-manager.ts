import "server-only";
import type { ProviderStatus } from "@/business-objects/provider";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

/** The most the API returns in one list. Older providers beyond this are found with search. */
export const adminListLimit = 200;

/** Providers for the admin console, newest first, optionally filtered by status and by name or storefront address. */
export async function listProvidersForAdmin(returnTo: string, status?: ProviderStatus, search?: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(
    marketplaceApi(token).GET("/v1/admin/providers", { params: { query: { status, search: search || undefined, limit: adminListLimit } } }),
  );
}

/** A provider as platform staff see it, including the private verification details. */
export async function getProviderForAdmin(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/providers/{providerId}", { params: { path: { providerId } } }));
}
