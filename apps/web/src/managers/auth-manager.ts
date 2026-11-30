import "server-only";
import { cache } from "react";
import { redirect } from "next/navigation";
import type { CurrentUser } from "@/business-objects/user";
import { ApiError, marketplaceApi, unwrap } from "@/external-services/marketplace-api";
import { readSession } from "@/external-services/session-cookie";

/**
 * The signed-in user, or null for a guest. Reads the session cookie, so call it only
 * inside a <Suspense> boundary. Deduplicated within one request.
 */
export const getCurrentUser = cache(async (): Promise<CurrentUser | null> => {
  const session = await readSession();
  if (!session) return null;
  try {
    const me = await unwrap(marketplaceApi(session.accessToken).GET("/v1/me"));
    return {
      id: me.id,
      email: me.email,
      displayName: me.displayName,
      platformRole: me.platformRole,
      hasMfa: me.hasMfa,
      memberships: me.memberships.map((m) => ({ providerId: m.providerId, role: m.role })),
    };
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null; // expired or revoked
    throw error;
  }
});

/** Server-side guard for protected pages: guests are sent to sign in and brought back afterwards. */
export async function requireUser(returnTo: string): Promise<CurrentUser> {
  const user = await getCurrentUser();
  if (!user) redirect(`/sign-in?next=${encodeURIComponent(returnTo)}`);
  return user;
}

/** Access token for calling the API on behalf of the signed-in user. Server only. */
export async function requireAccessToken(returnTo: string): Promise<string> {
  const session = await readSession();
  if (!session) redirect(`/sign-in?next=${encodeURIComponent(returnTo)}`);
  return session.accessToken;
}
