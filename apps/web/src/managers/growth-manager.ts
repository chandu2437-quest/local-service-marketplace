import "server-only";
import { connection } from "next/server";
import { featureFlags } from "@/config/env";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

/** Whether deals are switched on for this deployment. */
export const dealsEnabled = (): boolean => featureFlags().localDeals;

// ---- Reviews --------------------------------------------------------------------------------

/** Published reviews of a storefront with the average rating. */
export async function getProviderReviews(slug: string) {
  await connection();
  return unwrap(marketplaceApi().GET("/v1/providers/{slug}/reviews", { params: { path: { slug }, query: { limit: 20 } } }));
}

/** Whether the signed-in customer can review their booking, and their review; null when the booking is not theirs. */
export async function getBookingReview(bookingId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    return await unwrap(marketplaceApi(token).GET("/v1/reviews/bookings/{bookingId}", { params: { path: { bookingId } } }));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}

export async function listReviewsForStaff(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/reviews", { params: { query: { limit: 100 } } }));
}

// ---- Deals ----------------------------------------------------------------------------------

export async function listProviderDeals(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/deals", { params: { path: { providerId } } }));
}

/** Deals in force at a storefront; none while deals are switched off. */
export async function listStorefrontDeals(slug: string) {
  await connection();
  if (!dealsEnabled()) return [];
  return unwrap(marketplaceApi().GET("/v1/providers/{slug}/deals", { params: { path: { slug } } }));
}

/** Deals in force at providers serving a place. */
export async function listLocalDeals(location: string) {
  await connection();
  return unwrap(marketplaceApi().GET("/v1/deals", { params: { query: { location } } }));
}

// ---- Figures --------------------------------------------------------------------------------

export async function getProviderSummary(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/summary", { params: { path: { providerId } } }));
}

export async function getRevenueReport(returnTo: string, months = 6) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/reports/revenue", { params: { query: { months } } }));
}
