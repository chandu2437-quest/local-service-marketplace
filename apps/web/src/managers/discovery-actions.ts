"use server";

import { redirect } from "next/navigation";
import { addOnsFromParams, scopeValuesFromParams } from "@/business-objects/discovery";
import type { ActionState } from "@/business-objects/form-state";
import { safeNextPath } from "@/business-objects/navigation";
import { buildScopeInputs, mapPreviewErrors } from "@/business-objects/scope-inputs";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { readLocation, writeLocation } from "@/external-services/location-cookie";
import { readSession } from "@/external-services/session-cookie";
import { formValues, text } from "@/managers/action-support";
import { getPublicService } from "@/managers/discovery-manager";

/** Remembers the ZIP code or city a visitor typed, after the API has recognised it. */
export async function setLocation(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const query = text(formData, "location");
  if (query === "") return { fieldErrors: { location: ["Enter a ZIP code or city."] }, values };
  try {
    const place = await unwrap(marketplaceApi().GET("/v1/locations", { params: { query: { query } } }));
    await writeLocation(place);
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors?.location) return { fieldErrors: { location: error.fieldErrors.location }, values };
    return { error: error instanceof ApiError ? error.message : "Something went wrong. Please try again.", values };
  }
  redirect(safeNextPath(text(formData, "next"), "/"));
}

/**
 * Saves the price a visitor is looking at as a quote. The API validates the answers and
 * prices them again, so the saved total is the server's, whatever the page showed.
 */
export async function saveQuote(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const serviceId = text(formData, "serviceId");
  const [details, location, session] = await Promise.all([getPublicService(serviceId), readLocation(), readSession()]);
  if (!details) return { error: "This service is no longer offered. Go back to the results to choose another.", values };
  if (!location) return { error: "Choose your location first, so we can check the provider comes to you.", values };

  const fields = details.service.inputSchema.fields ?? [];
  const params = Object.fromEntries(Object.entries(values)) as Record<string, string | string[]>;
  params.addOn = formData.getAll("addOn").map(String);
  const { inputs, errors } = buildScopeInputs(fields, scopeValuesFromParams(fields, params));
  if (Object.keys(errors).length > 0) return { error: "Check your answers, then show the price again before saving it.", values };

  let quoteId: string;
  try {
    const quote = await unwrap(
      marketplaceApi(session?.accessToken).POST("/v1/quotes", {
        body: {
          serviceId,
          location: location.postalCode,
          inputs: inputs as never,
          addOns: addOnsFromParams(params, details.service.addOns.map((addOn) => addOn.key)),
        },
      }),
    );
    quoteId = quote.id;
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors) {
      const mapped = mapPreviewErrors(error.fieldErrors);
      return { error: "This price could not be saved.", summary: [...mapped.summary, ...Object.values(mapped.fieldErrors).flat()], values };
    }
    return { error: error instanceof ApiError ? error.message : "Something went wrong. Please try again.", values };
  }
  redirect(`/quotes/${quoteId}`);
}
