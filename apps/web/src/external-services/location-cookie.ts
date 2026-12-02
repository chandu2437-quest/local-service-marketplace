import "server-only";
import { cookies } from "next/headers";
import { connection } from "next/server";
import { env } from "@/config/env";

/** The place a visitor is looking for services in: postal code level, never an address. */
export type SavedLocation = { postalCode: string; city: string; region: string };

const cookieName = "marketplace_location";
const oneYear = 365 * 24 * 60 * 60;

/** The remembered place, or null when the visitor has not chosen one. Request-time work. */
export async function readLocation(): Promise<SavedLocation | null> {
  await connection();
  const raw = (await cookies()).get(cookieName)?.value;
  if (!raw) return null;
  try {
    const value = JSON.parse(raw) as Partial<SavedLocation>;
    const ok = [value.postalCode, value.city, value.region].every((part) => typeof part === "string" && part.length > 0 && part.length <= 100);
    return ok ? { postalCode: value.postalCode!, city: value.city!, region: value.region! } : null;
  } catch {
    return null; // not ours, or edited by hand
  }
}

/** Only callable from a Server Action or Route Handler. */
export async function writeLocation(location: SavedLocation): Promise<void> {
  (await cookies()).set({
    name: cookieName,
    value: JSON.stringify({ postalCode: location.postalCode, city: location.city, region: location.region }),
    httpOnly: true,
    secure: env().appEnv !== "development",
    sameSite: "lax",
    path: "/",
    maxAge: oneYear,
  });
}
