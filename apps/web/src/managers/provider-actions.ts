"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import type { ActionState } from "@/business-objects/form-state";
import { formValuesToRules, mapServiceErrors, type InputField, type RulesFromForm } from "@/business-objects/price-rules";
import { buildScopeInputs, mapPreviewErrors, previewInput } from "@/business-objects/scope-inputs";
import type { components } from "@/data-objects/api";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { failure, formValues, text } from "@/managers/action-support";
import { requireAccessToken } from "@/managers/auth-manager";
import { getCategoryDetails, pricingModelRequiresQuote } from "@/managers/catalog-manager";

export type PricePreviewState = ActionState & { breakdown?: components["schemas"]["PriceBreakdownResponse"] };

const checkFields = "Some details need your attention. See the message next to each one.";

/** Saved data changed, so nothing the browser cached about these pages can be trusted. */
function changed() {
  revalidatePath("/", "layout");
}

export async function createBusiness(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const token = await requireAccessToken("/business/new");
  let providerId: string;
  try {
    const created = await unwrap(
      marketplaceApi(token).POST("/v1/provider/organizations", {
        body: { typeKey: text(formData, "typeKey") || null, displayName: text(formData, "displayName"), timeZoneId: text(formData, "timeZoneId") },
      }),
    );
    providerId = created.id;
  } catch (error) {
    return failure(error, values, ["typeKey", "displayName", "timeZoneId"]);
  }
  changed();
  redirect(`/business/${providerId}?notice=created`);
}

export async function updateProfile(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const token = await requireAccessToken(`/business/${providerId}/profile`);
  try {
    await unwrap(
      marketplaceApi(token).PUT("/v1/provider/organizations/{providerId}", {
        params: { path: { providerId } },
        body: {
          displayName: text(formData, "displayName"),
          about: text(formData, "about"),
          timeZoneId: text(formData, "timeZoneId"),
          rowVersion: text(formData, "rowVersion"),
        },
      }),
    );
  } catch (error) {
    return failure(error, values, ["displayName", "about", "timeZoneId"]);
  }
  changed();
  redirect(`/business/${providerId}?notice=profile-saved`);
}

export async function changeSlug(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const token = await requireAccessToken(`/business/${providerId}/profile`);
  try {
    await unwrap(
      marketplaceApi(token).PUT("/v1/provider/organizations/{providerId}/slug", {
        params: { path: { providerId } },
        body: { slug: text(formData, "slug") },
      }),
    );
  } catch (error) {
    return failure(error, values, ["slug"]);
  }
  changed();
  redirect(`/business/${providerId}/profile?notice=address-saved`);
}

export async function saveServiceArea(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const token = await requireAccessToken(`/business/${providerId}/service-area`);
  const radius = text(formData, "serviceRadiusKm");
  if (!/^\d{1,6}$/.test(radius))
    return { fieldErrors: { serviceRadiusKm: ["Enter the distance in whole kilometres, for example 15."] }, values };
  try {
    await unwrap(
      marketplaceApi(token).PUT("/v1/provider/organizations/{providerId}/service-area", {
        params: { path: { providerId } },
        body: { postalCode: text(formData, "postalCode"), serviceRadiusKm: Number(radius) },
      }),
    );
  } catch (error) {
    return failure(error, values, ["postalCode", "serviceRadiusKm"]);
  }
  changed();
  redirect(`/business/${providerId}?notice=service-area-saved`);
}

export async function saveVerification(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const token = await requireAccessToken(`/business/${providerId}/verification`);
  try {
    await unwrap(
      marketplaceApi(token).PUT("/v1/provider/organizations/{providerId}/verification", {
        params: { path: { providerId } },
        body: {
          legalName: text(formData, "legalName"),
          licenseNumber: text(formData, "licenseNumber") || null,
          insuranceReference: text(formData, "insuranceReference") || null,
        },
      }),
    );
  } catch (error) {
    return failure(error, values, ["legalName", "licenseNumber", "insuranceReference"]);
  }
  changed();
  redirect(`/business/${providerId}?notice=verification-saved`);
}

export async function submitForReview(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const providerId = text(formData, "providerId");
  const token = await requireAccessToken(`/business/${providerId}`);
  try {
    await unwrap(marketplaceApi(token).POST("/v1/provider/organizations/{providerId}/submit", { params: { path: { providerId } } }));
  } catch (error) {
    // An incomplete checklist comes back with one message per unfinished step.
    if (error instanceof ApiError && error.fieldErrors)
      return { error: error.message, summary: Object.values(error.fieldErrors).flat() };
    return failure(error, {});
  }
  changed();
  redirect(`/business/${providerId}?notice=submitted`);
}

/** Creates or updates a service. Price rules are built from the category's questions, which are read again here. */
export async function saveService(_previous: ActionState, formData: FormData): Promise<ActionState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const serviceId = text(formData, "serviceId");
  const servicesPath = `/business/${providerId}/services`;
  const token = await requireAccessToken(serviceId ? `${servicesPath}/${serviceId}` : `${servicesPath}/new`);
  const api = marketplaceApi(token);

  let sent: RulesFromForm | null = null;
  let savedId: string;
  try {
    let categoryId: string;
    let fields: InputField[] | null;
    let requiresQuote: boolean;
    let currency: string;
    if (serviceId) {
      const existing = await unwrap(api.GET("/v1/provider/services/{serviceId}", { params: { path: { serviceId } } }));
      ({ categoryId, requiresQuote, currency } = existing.summary);
      fields = existing.inputSchema.fields;
    } else {
      const details = await getCategoryDetails(text(formData, "categorySlug"));
      if (!details?.currentSchema) return { error: "This category is not open for new services yet. Choose another category.", values };
      categoryId = details.category.id;
      fields = details.currentSchema.inputSchema.fields;
      requiresQuote = await pricingModelRequiresQuote(details.currentSchema.pricingModelKey);
      currency = details.currency;
    }

    const fieldErrors: Record<string, string[]> = {};
    const duration = text(formData, "durationMinutes");
    if (!/^\d{1,5}$/.test(duration)) fieldErrors.durationMinutes = ["Enter the length in whole minutes, for example 90."];
    if (!requiresQuote) {
      sent = formValuesToRules(values, fields, currency);
      Object.assign(fieldErrors, sent.errors);
    }
    if (Object.keys(fieldErrors).length > 0) return { error: checkFields, fieldErrors, values };

    const body = {
      categoryId,
      name: text(formData, "name"),
      description: text(formData, "description"),
      durationMinutes: Number(duration),
      priceRules: sent?.rules ?? null,
      rowVersion: serviceId ? text(formData, "rowVersion") : null,
    };
    const saved = serviceId
      ? await unwrap(api.PUT("/v1/provider/services/{serviceId}", { params: { path: { serviceId } }, body }))
      : await unwrap(api.POST("/v1/provider/organizations/{providerId}/services", { params: { path: { providerId } }, body }));
    savedId = saved.summary.id;
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors) {
      const { fieldErrors, summary } = mapServiceErrors(error.fieldErrors, sent);
      return { error: Object.keys(fieldErrors).length > 0 ? checkFields : error.message, fieldErrors, summary, values };
    }
    return failure(error, values);
  }
  changed();
  redirect(`${servicesPath}/${savedId}?notice=${serviceId ? "saved" : "created"}`);
}

async function changeServiceStatus(formData: FormData, change: "publish" | "archive"): Promise<ActionState> {
  const providerId = text(formData, "providerId");
  const serviceId = text(formData, "serviceId");
  const page = `/business/${providerId}/services/${serviceId}`;
  const token = await requireAccessToken(page);
  const api = marketplaceApi(token);
  const params = { path: { serviceId } };
  try {
    await unwrap(
      change === "publish"
        ? api.POST("/v1/provider/services/{serviceId}/publish", { params })
        : api.POST("/v1/provider/services/{serviceId}/archive", { params }),
    );
  } catch (error) {
    return failure(error, {});
  }
  changed();
  redirect(`${page}?notice=${change === "publish" ? "published" : "archived"}`);
}

export async function publishService(_previous: ActionState, formData: FormData): Promise<ActionState> {
  return changeServiceStatus(formData, "publish");
}

export async function archiveService(_previous: ActionState, formData: FormData): Promise<ActionState> {
  return changeServiceStatus(formData, "archive");
}

/** Prices a sample job with the API's pricing engine. Nothing is calculated in the browser or here. */
export async function previewPrice(_previous: PricePreviewState, formData: FormData): Promise<PricePreviewState> {
  const values = formValues(formData);
  const providerId = text(formData, "providerId");
  const serviceId = text(formData, "serviceId");
  const token = await requireAccessToken(`/business/${providerId}/services/${serviceId}`);
  const api = marketplaceApi(token);
  const params = { path: { serviceId } };
  const addOns = formData.getAll(previewInput.addOn).map(String);
  const selected = Object.fromEntries(addOns.map((key) => [`${previewInput.addOn}.${key}`, "on"]));
  const kept = { ...values, ...selected };
  try {
    const service = await unwrap(api.GET("/v1/provider/services/{serviceId}", { params }));
    const { inputs, errors } = buildScopeInputs(service.inputSchema.fields, values);
    if (Object.keys(errors).length > 0) return { fieldErrors: errors, values: kept };
    const breakdown = await unwrap(
      // The generated type for `inputs` is an empty object; the API accepts one answer per schema field.
      api.POST("/v1/provider/services/{serviceId}/price-preview", { params, body: { inputs: inputs as Record<string, never>, addOns } }),
    );
    return { breakdown, values: kept };
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors) {
      const { fieldErrors, summary } = mapPreviewErrors(error.fieldErrors);
      return { error: Object.keys(fieldErrors).length > 0 ? undefined : error.message, fieldErrors, summary, values: kept };
    }
    return failure(error, kept);
  }
}
