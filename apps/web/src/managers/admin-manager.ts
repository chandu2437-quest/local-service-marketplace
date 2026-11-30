import "server-only";
import { marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { requireAccessToken } from "@/managers/auth-manager";

export async function listProvidersForAdmin(returnTo: string) {
  const token = await requireAccessToken(returnTo);
  return unwrap(marketplaceApi(token).GET("/v1/admin/providers"));
}
