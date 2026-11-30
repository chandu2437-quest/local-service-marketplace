import "server-only";
import { connection } from "next/server";
import { groupCategories } from "@/business-objects/catalog";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";

/** Categories for the home page. Fetched per request so new inventory shows immediately. */
export async function listCategories() {
  await connection();
  return groupCategories(await unwrap(marketplaceApi().GET("/v1/categories")));
}

/** A category with the questions (input schema) its services are priced from, or null if unknown. */
export async function getCategoryDetails(slug: string) {
  await connection();
  try {
    return await unwrap(marketplaceApi().GET("/v1/categories/{slug}", { params: { path: { slug } } }));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}

/** True when services under this pricing model are quoted by the provider instead of priced up front. */
export async function pricingModelRequiresQuote(pricingModelKey: string | null | undefined) {
  await connection();
  const models = await unwrap(marketplaceApi().GET("/v1/pricing-models"));
  return models.find((model) => model.key === pricingModelKey)?.requiresQuote ?? false;
}
