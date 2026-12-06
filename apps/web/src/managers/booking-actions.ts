"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import { hoursFromForm, hoursInput, zonedToUtc } from "@/business-objects/booking";
import type { ActionState } from "@/business-objects/form-state";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";

const changed = () => revalidatePath("/", "layout");

/** The API's address field paths, by the form's input names. */
const addressFields: Record<string, string> = {
  "address.line1": "line1",
  "address.line2": "line2",
  "address.city": "city",
  "address.region": "region",
  "address.postalCode": "postalCode",
  accessInstructions: "accessInstructions",
};

/**
 * Checkout: reserves the chosen time, then creates the booking that waits for payment.
 * The form carries an idempotency key, so pressing the button twice cannot book twice.
 */
export async function startCheckout(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const quoteId = text(formData, "quoteId");
  const token = await requireAccessToken(`/checkout/${quoteId}`);
  const startUtc = text(formData, "startUtc");
  if (startUtc === "") return { fieldErrors: { startUtc: ["Choose a time."] }, values };

  const api = marketplaceApi(token);
  let bookingId: string;
  try {
    const hold = await unwrap(api.POST("/v1/holds", { body: { quoteId, startUtc } }));
    const booking = await unwrap(
      api.POST("/v1/bookings", {
        params: { header: { "Idempotency-Key": text(formData, "idempotencyKey") } },
        body: {
          holdId: hold.id,
          address: {
            line1: text(formData, "line1"),
            line2: text(formData, "line2") || null,
            city: text(formData, "city"),
            region: text(formData, "region"),
            postalCode: text(formData, "postalCode"),
          },
          accessInstructions: text(formData, "accessInstructions") || null,
        },
      }),
    );
    bookingId = booking.id;
  } catch (error) {
    if (error instanceof ApiError && error.code === "booking.slot_unavailable")
      return { fieldErrors: { startUtc: ["Someone else has just taken that time. Choose another one."] }, values, stale: true };
    if (error instanceof ApiError && error.fieldErrors) {
      const fieldErrors: Record<string, string[]> = {};
      const summary: string[] = [];
      for (const [path, messages] of Object.entries(error.fieldErrors)) {
        if (addressFields[path]) fieldErrors[addressFields[path]] = messages;
        else summary.push(...messages);
      }
      return { fieldErrors, summary, values };
    }
    return failure(error, values);
  }
  changed();
  redirect(`/checkout/pay/${bookingId}`);
}

/** Sandbox payment page: plays the processor's part. The booking is confirmed by the API's webhook path, not here. */
export async function paySandbox(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const bookingId = text(formData, "bookingId");
  const outcome = text(formData, "outcome") === "failed" ? "failed" : "succeeded";
  const token = await requireAccessToken(`/checkout/pay/${bookingId}`);
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/payments/sandbox/bookings/{bookingId}/simulate", { params: { path: { bookingId } }, body: { outcome } }),
    );
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(outcome === "failed" ? `/checkout/pay/${bookingId}?declined=1` : `/bookings/${bookingId}?notice=paid`);
}

export async function cancelBooking(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const bookingId = text(formData, "bookingId");
  const returnTo = text(formData, "returnTo") || `/bookings/${bookingId}`;
  const token = await requireAccessToken(returnTo);
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/bookings/{bookingId}/cancel", { params: { path: { bookingId } }, body: { reason: text(formData, "reason") || null } }),
    );
  } catch (error) {
    return failure(error, values, ["reason"]);
  }
  changed();
  redirect(`${returnTo}${returnTo.includes("?") ? "&" : "?"}notice=cancelled`);
}

/** A provider starts or completes a job. */
export async function moveBooking(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const bookingId = text(formData, "bookingId");
  const providerId = text(formData, "providerId");
  const step = text(formData, "step") === "complete" ? "complete" : "start";
  const returnTo = `/business/${providerId}/calendar`;
  const token = await requireAccessToken(returnTo);
  const api = marketplaceApi(token);
  const params = { path: { bookingId } };
  try {
    await unwrap(step === "start" ? api.POST("/v1/provider/bookings/{bookingId}/start", { params }) : api.POST("/v1/provider/bookings/{bookingId}/complete", { params }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${returnTo}?notice=${step === "start" ? "started" : "completed"}`);
}

export async function saveHours(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const returnTo = `/business/${providerId}/calendar`;
  const token = await requireAccessToken(returnTo);
  const { windows, errors } = hoursFromForm(values);
  const buffer = Number(text(formData, hoursInput.buffer));
  if (!Number.isInteger(buffer) || buffer < 0) errors[hoursInput.buffer] = ["Enter a whole number of minutes, 0 or more."];
  if (Object.keys(errors).length > 0) return { error: "Some times need your attention.", fieldErrors: errors, values };
  try {
    await unwrap(
      marketplaceApi(token).PUT("/v1/provider/organizations/{providerId}/calendar", {
        params: { path: { providerId } },
        body: { travelBufferMinutes: buffer, windows },
      }),
    );
  } catch (error) {
    return failure(error, values, [hoursInput.buffer]);
  }
  changed();
  redirect(`${returnTo}?notice=hours`);
}

export async function addTimeOff(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const returnTo = `/business/${providerId}/calendar`;
  const token = await requireAccessToken(returnTo);
  const timeZone = text(formData, "timeZone");
  const startUtc = zonedToUtc(text(formData, "date"), text(formData, "from"), timeZone);
  const endUtc = zonedToUtc(text(formData, "date"), text(formData, "until"), timeZone);
  const fieldErrors: Record<string, string[]> = {};
  if (!startUtc) fieldErrors.date = ["Choose a date and a start time."];
  if (!endUtc) fieldErrors.until = ["Choose an end time."];
  if (Object.keys(fieldErrors).length > 0) return { fieldErrors, values };
  try {
    await unwrap(
      marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/calendar/time-off", {
        params: { path: { providerId } },
        body: { startUtc: startUtc!, endUtc: endUtc!, reason: text(formData, "reason") || null },
      }),
    );
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors?.endUtc) return { fieldErrors: { until: error.fieldErrors.endUtc }, values };
    return failure(error, values, ["reason"]);
  }
  changed();
  redirect(`${returnTo}?notice=timeoff`);
}

export async function removeTimeOff(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const providerId = text(formData, "providerId");
  const returnTo = `/business/${providerId}/calendar`;
  const token = await requireAccessToken(returnTo);
  try {
    await unwrap(marketplaceApi(token).DELETE("/v1/provider/time-off/{timeOffId}", { params: { path: { timeOffId: text(formData, "timeOffId") } } }));
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${returnTo}?notice=timeoff-removed`);
}

/** Starts the payment processor's payout onboarding for a business. */
export async function setUpPayouts(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const providerId = text(formData, "providerId");
  const returnTo = `/business/${providerId}/calendar`;
  const token = await requireAccessToken(returnTo);
  let onboardingUrl: string | null;
  try {
    const account = await unwrap(
      marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/payouts/onboarding", { params: { path: { providerId } } }),
    );
    onboardingUrl = account.status === "Ready" ? null : account.onboardingUrl;
  } catch (error) {
    return failure(error, {});
  }
  changed();
  // A real processor asks for the owner's details on its own form and sends them back to the calendar.
  redirect(onboardingUrl ?? `${returnTo}?notice=payouts`);
}
