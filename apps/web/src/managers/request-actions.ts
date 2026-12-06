"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import type { ActionState } from "@/business-objects/form-state";
import { moneyProblem, parseMoney } from "@/business-objects/money";
import { isCalendarDate } from "@/business-objects/booking";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";

const changed = () => revalidatePath("/", "layout");

/** Reads an optional typed amount; `undefined` means it could not be read (the problem is recorded). */
function optionalAmount(formData: FormData, name: string, errors: Record<string, string[]>): number | null | undefined {
  const typed = text(formData, name);
  if (typed === "") return null;
  const parsed = parseMoney(typed);
  if (parsed.ok) return parsed.amount;
  errors[name] = [moneyProblem(parsed.reason)];
  return undefined;
}

/** Publishes a request for offers. */
export async function postRequest(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const token = await requireAccessToken("/requests/new");
  const fieldErrors: Record<string, string[]> = {};
  const budgetMin = optionalAmount(formData, "budgetMin", fieldErrors);
  const budgetMax = optionalAmount(formData, "budgetMax", fieldErrors);
  const preferredDate = text(formData, "preferredDate");
  if (preferredDate !== "" && !isCalendarDate(preferredDate)) fieldErrors.preferredDate = ["Choose a date."];
  if (Object.keys(fieldErrors).length > 0) return { fieldErrors, values };

  let requestId: string;
  try {
    const request = await unwrap(
      marketplaceApi(token).POST("/v1/requests", {
        body: {
          categoryId: text(formData, "categoryId") || null,
          description: text(formData, "description"),
          location: text(formData, "location"),
          preferredDate: preferredDate || null,
          budgetMin: budgetMin ?? null,
          budgetMax: budgetMax ?? null,
        },
      }),
    );
    requestId = request.id;
  } catch (error) {
    return failure(error, values, ["categoryId", "description", "location", "preferredDate", "budgetMin", "budgetMax"]);
  }
  changed();
  redirect(`/requests/${requestId}?notice=posted`);
}

export async function withdrawRequest(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const requestId = text(formData, "requestId");
  const token = await requireAccessToken(`/requests/${requestId}`);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/requests/{requestId}/withdraw", { params: { path: { requestId } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`/requests/${requestId}?notice=withdrawn`);
}

/** Accepts an offer and goes straight on to choosing a time for it. */
export async function acceptOffer(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const [requestId, offerId] = [text(formData, "requestId"), text(formData, "offerId")];
  const token = await requireAccessToken(`/requests/${requestId}`);
  let quoteId: string | null | undefined;
  try {
    const request = await unwrap(marketplaceApi(token).POST("/v1/offers/{offerId}/accept", { params: { path: { offerId } } }));
    quoteId = request.offers.find((offer) => offer.id === offerId)?.quoteId;
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(quoteId ? `/checkout/${quoteId}` : `/requests/${requestId}`);
}

async function answerOffer(formData: FormData, answer: "decline" | "release", notice: string): Promise<ActionState> {
  const [requestId, offerId] = [text(formData, "requestId"), text(formData, "offerId")];
  const token = await requireAccessToken(`/requests/${requestId}`);
  try {
    await unwrap(
      answer === "decline"
        ? marketplaceApi(token).POST("/v1/offers/{offerId}/decline", { params: { path: { offerId } } })
        : marketplaceApi(token).POST("/v1/offers/{offerId}/release", { params: { path: { offerId } } }),
    );
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`/requests/${requestId}?notice=${notice}`);
}

export async function declineOffer(_previous: ActionState, formData: FormData): Promise<ActionState> {
  return answerOffer(formData, "decline", "declined");
}

/** Lets go of the accepted offer so another one can be chosen. */
export async function releaseOffer(_previous: ActionState, formData: FormData): Promise<ActionState> {
  return answerOffer(formData, "release", "released");
}

// ---- Provider side ---------------------------------------------------------------------------

/** A business owner offers a price for a request. The offer is valid until the end of the chosen day, UTC. */
export async function sendOffer(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const [providerId, requestId] = [text(formData, "providerId"), text(formData, "requestId")];
  const returnTo = `/business/${providerId}/opportunities/${requestId}`;
  const token = await requireAccessToken(returnTo);

  const fieldErrors: Record<string, string[]> = {};
  const amount = parseMoney(text(formData, "amount"));
  if (!amount.ok) fieldErrors.amount = [moneyProblem(amount.reason)];
  const hours = text(formData, "durationHours");
  const durationMinutes = hours === "" ? null : Math.round(Number(hours) * 60);
  if (durationMinutes !== null && !Number.isFinite(durationMinutes)) fieldErrors.durationHours = ["Enter a number of hours, for example 1.5."];
  const validUntil = text(formData, "validUntil");
  if (!isCalendarDate(validUntil)) fieldErrors.validUntil = ["Choose the last day the offer is valid."];
  if (Object.keys(fieldErrors).length > 0 || !amount.ok) return { fieldErrors, values };

  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/requests/{requestId}/offers", {
        params: { path: { requestId } },
        body: {
          providerId,
          serviceId: text(formData, "serviceId") || null,
          amount: amount.amount,
          durationMinutes,
          included: text(formData, "included"),
          exclusions: text(formData, "exclusions") || null,
          validUntilUtc: `${validUntil}T23:59:00Z`,
        },
      }),
    );
  } catch (error) {
    const state = failure(error, values, ["serviceId", "amount", "durationMinutes", "included", "exclusions", "validUntilUtc"]);
    // The form names two inputs differently from the API.
    const errors = state.fieldErrors ?? {};
    if (errors.durationMinutes) errors.durationHours = errors.durationMinutes;
    if (errors.validUntilUtc) errors.validUntil = errors.validUntilUtc;
    return state;
  }
  changed();
  redirect(`${returnTo}?notice=sent`);
}

export async function withdrawOffer(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const [providerId, requestId, offerId] = [text(formData, "providerId"), text(formData, "requestId"), text(formData, "offerId")];
  const returnTo = `/business/${providerId}/opportunities/${requestId}`;
  const token = await requireAccessToken(returnTo);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/offers/{offerId}/withdraw", { params: { path: { providerId, offerId } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${returnTo}?notice=offer-withdrawn`);
}

export async function dismissOpportunity(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const [providerId, requestId] = [text(formData, "providerId"), text(formData, "requestId")];
  const token = await requireAccessToken(`/business/${providerId}/opportunities`);
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/opportunities/{requestId}/dismiss", { params: { path: { providerId, requestId } } }),
    );
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`/business/${providerId}/opportunities?notice=dismissed`);
}
