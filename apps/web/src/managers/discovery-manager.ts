import "server-only";
import { connection } from "next/server";
import type { SortOrder } from "@/business-objects/discovery";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { readLocation, type SavedLocation } from "@/external-services/location-cookie";
import { readSession } from "@/external-services/session-cookie";

export type ScopeInputs = Record<string, number | boolean | string>;

/** The place the visitor chose, or null. Reads a cookie, so call it inside a <Suspense> boundary. */
export function getLocation(): Promise<SavedLocation | null> {
  return readLocation();
}

/** Calls the API as the signed-in person when there is one, and as a guest otherwise. */
async function api() {
  const session = await readSession();
  return marketplaceApi(session?.accessToken);
}

/** Providers of one service near a place, each priced for the same answers. */
export async function searchServices(query: {
  category: string;
  location: string;
  scope: ScopeInputs;
  providerType?: string;
  maxTotal?: number;
  sort: SortOrder;
  nearby: boolean;
  cursor?: string;
}) {
  await connection();
  return unwrap(
    marketplaceApi().GET("/v1/services/search", {
      params: {
        query: {
          category: query.category,
          location: query.location,
          scope: JSON.stringify(query.scope),
          providerType: query.providerType || undefined,
          maxTotal: query.maxTotal,
          sort: query.sort,
          nearby: query.nearby || undefined,
          cursor: query.cursor || undefined,
        },
      },
    }),
  );
}

/** Up to three services of one kind, side by side for the same answers. */
export async function compareServices(serviceIds: string[], location: string, scope: ScopeInputs) {
  await connection();
  return unwrap(
    marketplaceApi().GET("/v1/services/compare", {
      params: { query: { serviceIds: serviceIds.join(","), location, scope: JSON.stringify(scope) } },
    }),
  );
}

/** Services (by name or another word for them) and providers (by name) matching what was typed. */
export async function searchText(text: string) {
  await connection();
  return unwrap(marketplaceApi().GET("/v1/search", { params: { query: { q: text } } }));
}

/** One published service with its questions and add-ons, or null when it is not (or no longer) offered. */
export async function getPublicService(serviceId: string) {
  await connection();
  try {
    return await unwrap(marketplaceApi().GET("/v1/services/{serviceId}", { params: { path: { serviceId } } }));
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) return null;
    throw error;
  }
}

/** The price of one service for these answers and add-ons at a place. Nothing is saved. */
export async function priceService(serviceId: string, location: string, inputs: ScopeInputs, addOns: string[]) {
  await connection();
  return unwrap(
    marketplaceApi().POST("/v1/services/{serviceId}/price", {
      params: { path: { serviceId } },
      body: { location, inputs: inputs as never, addOns },
    }),
  );
}

/** A saved quote, or null when it does not exist or belongs to someone else. */
export async function getQuote(quoteId: string) {
  try {
    return await unwrap((await api()).GET("/v1/quotes/{quoteId}", { params: { path: { quoteId } } }));
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) return null;
    throw error;
  }
}

/**
 * Businesses of one kind near a place that have not joined, from an outside source.
 * Null when there is nothing to show or the lookup failed: the page works without them.
 */
export async function listOutsideListings(category: string, location: string) {
  await connection();
  try {
    const result = await unwrap(marketplaceApi().GET("/v1/listings/outside", { params: { query: { category, location } } }));
    return result.sourceName && result.listings.length > 0 ? result : null;
  } catch {
    return null;
  }
}
