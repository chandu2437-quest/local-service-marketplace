"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import { zonedToUtc } from "@/business-objects/booking";
import type { ActionState } from "@/business-objects/form-state";
import { endOfDayUtc } from "@/business-objects/growth";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";

const changed = () => revalidatePath("/", "layout");

/** The customer of a completed booking reviews it. */
export async function createReview(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const bookingId = text(formData, "bookingId");
  const page = `/bookings/${bookingId}`;
  const token = await requireAccessToken(page);
  const rating = Number.parseInt(text(formData, "rating"), 10);
  if (!(rating >= 1 && rating <= 5)) return { fieldErrors: { rating: ["Choose a number of stars."] }, values };
  try {
    await unwrap(marketplaceApi(token).POST("/v1/reviews", { body: { bookingId, rating, text: text(formData, "text") || null } }));
  } catch (error) {
    return failure(error, values, ["rating", "text"]);
  }
  changed();
  redirect(`${page}?notice=reviewed`);
}

/** An admin hides or restores a review, with a recorded reason. */
export async function moderateReview(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const reviewId = text(formData, "reviewId");
  const hide = text(formData, "decision") === "hide";
  const token = await requireAccessToken("/admin/reviews");
  const api = marketplaceApi(token);
  const request = { params: { path: { reviewId } }, body: { reason: text(formData, "reason") } };
  try {
    if (hide) await unwrap(api.POST("/v1/admin/reviews/{reviewId}/hide", request));
    else await unwrap(api.POST("/v1/admin/reviews/{reviewId}/restore", request));
  } catch (error) {
    return failure(error, values, ["reason"]);
  }
  changed();
  redirect(`/admin/reviews?notice=${hide ? "hidden" : "restored"}`);
}

export async function createDeal(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const page = `/business/${providerId}/deals`;
  const token = await requireAccessToken(page);
  const fieldErrors: Record<string, string[]> = {};
  const serviceId = text(formData, "serviceId");
  const percentOff = Number.parseInt(text(formData, "percentOff"), 10);
  // The deal runs through the chosen day, in the business's own time zone.
  const endsAtUtc = endOfDayUtc(text(formData, "endsOn"), text(formData, "timeZone"), zonedToUtc);
  if (!serviceId) fieldErrors.serviceId = ["Choose the service the deal is for."];
  if (!Number.isInteger(percentOff)) fieldErrors.percentOff = ["Enter the discount as a whole number, for example 20."];
  if (!endsAtUtc) fieldErrors.endsAtUtc = ["Choose the last day of the deal."];
  if (Object.keys(fieldErrors).length > 0) return { fieldErrors, values };
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/deals", {
        params: { path: { providerId } },
        body: { serviceId, title: text(formData, "title"), percentOff, startsAtUtc: null, endsAtUtc },
      }),
    );
  } catch (error) {
    return failure(error, values, ["serviceId", "title", "percentOff", "endsAtUtc"]);
  }
  changed();
  redirect(`${page}?notice=created`);
}

export async function endDeal(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const providerId = text(formData, "providerId");
  const dealId = text(formData, "dealId");
  const page = `/business/${providerId}/deals`;
  const token = await requireAccessToken(page);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/provider/deals/{dealId}/end", { params: { path: { dealId } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${page}?notice=ended`);
}
