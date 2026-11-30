import "server-only";
import { connection } from "next/server";
import { groupCategories } from "@/business-objects/catalog";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";

/** Categories for the home page. Fetched per request so new inventory shows immediately. */
export async function listCategories() {
  await connection();
  return groupCategories(await unwrap(marketplaceApi().GET("/v1/categories")));
}
