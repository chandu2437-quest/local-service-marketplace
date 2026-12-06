import "server-only";
import { connection } from "next/server";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

/**
 * Start times a consumer can choose for a service, by the provider's local day. Public.
 * For a price agreed in an offer, pass that quote and the signed-in person's return path:
 * the times then fit the job length agreed in the offer.
 */
export async function getSlots(serviceId: string, from: string | undefined, days: number, agreed?: { quoteId: string; returnTo: string }) {
  await connection();
  const token = agreed ? await requireAccessToken(agreed.returnTo) : undefined;
  return unwrap(
    marketplaceApi(token).GET("/v1/services/{serviceId}/slots", { params: { path: { serviceId }, query: { from, days, quoteId: agreed?.quoteId } } }),
  );
}

/** A booking as the signed-in person may see it, or null when it is not theirs to see. */
export async function getBooking(bookingId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  try {
    return await unwrap(marketplaceApi(token).GET("/v1/bookings/{bookingId}", { params: { path: { bookingId } } }));
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) return null;
    throw error;
  }
}

export async function listMyBookings(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/bookings"));
}

/** A provider's jobs from yesterday onwards. */
export async function listProviderBookings(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/bookings", { params: { path: { providerId } } }));
}

export async function getProviderCalendar(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/calendar", { params: { path: { providerId } } }));
}

/** Where the customer pays for a booking: the processor's hosted page, or none with the sandbox processor. */
export async function getPaymentPage(bookingId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/payments/bookings/{bookingId}/page", { params: { path: { bookingId } } }));
}

export async function getPayoutAccount(providerId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/provider/organizations/{providerId}/payouts", { params: { path: { providerId } } }));
}
