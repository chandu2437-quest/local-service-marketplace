import "server-only";
import type { BookingAttention, CaseStatus, RefundStatus } from "@/business-objects/operations";
import type { BookingStatus } from "@/business-objects/booking";
import type { components } from "@/data-objects/api";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

/** The most the API returns in one staff list. */
export const staffListLimit = 200;

const notFoundAsNull = async <T>(load: () => Promise<T>): Promise<T | null> => {
  try {
    return await load();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) return null;
    throw error;
  }
};

// ---- The person who reports a problem ------------------------------------------------------

export async function listMyCases(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/cases"));
}

/** A case as the person who opened it sees it, or null when it is not theirs. */
export async function getMyCase(caseId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return notFoundAsNull(() => unwrap(marketplaceApi(token).GET("/v1/cases/{caseId}", { params: { path: { caseId } } })));
}

// ---- Platform staff -------------------------------------------------------------------------

export async function listCasesForStaff(returnTo: string, filter: { status?: CaseStatus; openOnly?: boolean; mineOnly?: boolean; overdueOnly?: boolean; bookingId?: string } = {}) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/cases", { params: { query: { ...filter, limit: staffListLimit } } }));
}

export async function getCaseForStaff(caseId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/cases/{caseId}", { params: { path: { caseId } } }));
}

export async function listBookingsForStaff(
  returnTo: string,
  filter: { status?: BookingStatus; attention?: BookingAttention; attentionOnly?: boolean; search?: string } = {},
) {
  const token = await requireAccessToken(returnTo);
  return unwrap(
    marketplaceApi(token).GET("/v1/admin/bookings", { params: { query: { ...filter, search: filter.search || undefined, limit: staffListLimit } } }),
  );
}

export async function getBookingForStaff(bookingId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/bookings/{bookingId}", { params: { path: { bookingId } } }));
}

/** The payment of a booking with its ledger and refunds; null when the booking never had a payment. */
export async function getBookingPayment(bookingId: string, returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return notFoundAsNull(() => unwrap(marketplaceApi(token).GET("/v1/admin/bookings/{bookingId}/payment", { params: { path: { bookingId } } })));
}

export async function listRefunds(returnTo: string, status?: RefundStatus) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/refunds", { params: { query: { status, limit: staffListLimit } } }));
}

export async function getReconciliation(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/reconciliation"));
}

export async function listRequestsForStaff(returnTo: string, status?: components["schemas"]["RequestStatus"]) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/requests", { params: { query: { status, limit: 100 } } }));
}

export async function listAudit(
  returnTo: string,
  filter: { entityType?: string; entityId?: string; action?: string; beforeId?: number; limit?: number } = {},
) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/audit", { params: { query: { ...filter, limit: filter.limit ?? 50 } } }));
}

export async function listDeadLetters(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/outbox/dead-letters"));
}

export async function listFeatureFlags(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/feature-flags"));
}

/** How much is waiting for staff in each part of the console. */
export async function getAttentionCounts(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  const api = marketplaceApi(token);
  const [cases, bookings, refunds, reconciliation, deadLetters] = await Promise.all([
    unwrap(api.GET("/v1/admin/cases", { params: { query: { openOnly: true, limit: staffListLimit } } })),
    unwrap(api.GET("/v1/admin/bookings", { params: { query: { attentionOnly: true, limit: staffListLimit } } })),
    unwrap(api.GET("/v1/admin/refunds", { params: { query: { status: "PendingApproval", limit: staffListLimit } } })),
    unwrap(api.GET("/v1/admin/reconciliation")),
    unwrap(api.GET("/v1/admin/outbox/dead-letters")),
  ]);
  return {
    openCases: cases.length,
    overdueCases: cases.filter((c) => c.overdue).length,
    bookings: bookings.length,
    refunds: refunds.length,
    findings: reconciliation.findings.length,
    deadLetters: deadLetters.length,
  };
}
