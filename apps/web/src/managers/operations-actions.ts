"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import type { ActionState } from "@/business-objects/form-state";
import { moneyProblem, parseMoney } from "@/business-objects/money";
import type { CaseKind, CaseOutcome } from "@/business-objects/operations";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";

const changed = () => revalidatePath("/", "layout");

const withNotice = (path: string, notice: string) => `${path}${path.includes("?") ? "&" : "?"}notice=${notice}`;

// ---- The person who reports a problem ------------------------------------------------------

export async function openCase(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const bookingId = text(formData, "bookingId");
  const token = await requireAccessToken(`/support/new?booking=${bookingId}`);
  const kind = text(formData, "kind");
  const description = text(formData, "description");
  // Checked here first, so both gaps are pointed out at once.
  const fieldErrors: Record<string, string[]> = {};
  if (!kind) fieldErrors.kind = ["Choose what the problem is about."];
  if (!description) fieldErrors.description = ["Tell us what happened."];
  if (Object.keys(fieldErrors).length > 0) return { fieldErrors, values };
  let caseId: string;
  try {
    const opened = await unwrap(marketplaceApi(token).POST("/v1/cases", { body: { bookingId, kind: kind as CaseKind, description } }));
    caseId = opened.id;
  } catch (error) {
    return failure(error, values, ["kind", "description"]);
  }
  changed();
  redirect(`/support/cases/${caseId}?notice=opened`);
}

export async function addCaseMessage(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const caseId = text(formData, "caseId");
  const page = `/support/cases/${caseId}`;
  const token = await requireAccessToken(page);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/cases/{caseId}/messages", { params: { path: { caseId } }, body: { body: text(formData, "body") } }));
  } catch (error) {
    return failure(error, values, ["body"]);
  }
  changed();
  redirect(`${page}?notice=sent`);
}

// ---- Platform staff -------------------------------------------------------------------------

export async function takeCase(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const caseId = text(formData, "caseId");
  const page = `/admin/cases/${caseId}`;
  const token = await requireAccessToken(page);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/admin/cases/{caseId}/take", { params: { path: { caseId } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${page}?notice=taken`);
}

export async function addStaffCaseMessage(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const caseId = text(formData, "caseId");
  const internal = text(formData, "audience") !== "opener";
  const page = `/admin/cases/${caseId}`;
  const token = await requireAccessToken(page);
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/admin/cases/{caseId}/messages", { params: { path: { caseId } }, body: { body: text(formData, "body"), internal } }),
    );
  } catch (error) {
    return failure(error, values, ["body"]);
  }
  changed();
  redirect(`${page}?notice=${internal ? "noted" : "replied"}`);
}

export async function resolveCase(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const caseId = text(formData, "caseId");
  const page = `/admin/cases/${caseId}`;
  const token = await requireAccessToken(page);
  const outcome = text(formData, "outcome");
  if (!outcome) return { fieldErrors: { outcome: ["Choose how the case ended."] }, values };
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/admin/cases/{caseId}/resolve", {
        params: { path: { caseId } },
        body: { outcome: outcome as CaseOutcome, resolution: text(formData, "resolution") },
      }),
    );
  } catch (error) {
    return failure(error, values, ["outcome", "resolution"]);
  }
  changed();
  redirect(`${page}?notice=resolved`);
}

/** An admin refunds part or all of a booking. Large refunds wait for a second admin. */
export async function refundBooking(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const bookingId = text(formData, "bookingId");
  const returnTo = text(formData, "returnTo") || `/admin/bookings/${bookingId}`;
  const token = await requireAccessToken(returnTo);
  const amount = parseMoney(text(formData, "amount"));
  if (!amount.ok) return { fieldErrors: { amount: [amount.reason === "empty" ? "Enter the amount to refund." : moneyProblem(amount.reason)] }, values };
  let waiting: boolean;
  try {
    const refund = await unwrap(
      marketplaceApi(token).POST("/v1/admin/bookings/{bookingId}/refunds", {
        params: { path: { bookingId } },
        body: { amount: amount.amount, reason: text(formData, "reason"), caseId: text(formData, "caseId") || null },
      }),
    );
    waiting = refund.status === "PendingApproval";
  } catch (error) {
    return failure(error, values, ["amount", "reason"]);
  }
  changed();
  redirect(withNotice(returnTo, waiting ? "refund-waiting" : "refunded"));
}

export async function decideRefund(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const refundId = text(formData, "refundId");
  const returnTo = text(formData, "returnTo") || "/admin/payments";
  const approve = text(formData, "decision") === "approve";
  const token = await requireAccessToken(returnTo);
  const api = marketplaceApi(token);
  const params = { path: { refundId } };
  try {
    if (approve) await unwrap(api.POST("/v1/admin/refunds/{refundId}/approve", { params }));
    else await unwrap(api.POST("/v1/admin/refunds/{refundId}/reject", { params, body: { reason: text(formData, "reason") } }));
  } catch (error) {
    return failure(error, values, ["reason"]);
  }
  changed();
  redirect(withNotice(returnTo, approve ? "refund-approved" : "refund-rejected"));
}

export async function runReconciliation(): Promise<ActionState> {
  const token = await requireAccessToken("/admin/payments");
  try {
    await unwrap(marketplaceApi(token).POST("/v1/admin/reconciliation/runs"));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect("/admin/payments?notice=reconciled");
}

/** An admin closes a job the provider left open as done. */
export async function completeBookingAsStaff(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const bookingId = text(formData, "bookingId");
  const page = `/admin/bookings/${bookingId}`;
  const token = await requireAccessToken(page);
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/admin/bookings/{bookingId}/complete", { params: { path: { bookingId } }, body: { reason: text(formData, "reason") } }),
    );
  } catch (error) {
    return failure(error, values, ["reason"]);
  }
  changed();
  redirect(`${page}?notice=completed`);
}

export async function retryDeadLetter(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const eventId = text(formData, "eventId");
  const token = await requireAccessToken("/admin/system");
  try {
    await unwrap(marketplaceApi(token).POST("/v1/admin/outbox/dead-letters/{eventId}/retry", { params: { path: { eventId } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect("/admin/system?notice=retried");
}
