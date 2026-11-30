import "server-only";
import { cookies } from "next/headers";
import { connection } from "next/server";
import { sealData, unsealData } from "iron-session";
import { env } from "@/config/env";

/** What the encrypted, httpOnly session cookie holds. */
export type Session = { accessToken: string; expiresAt: string };

export async function readSession(): Promise<Session | null> {
  // Validating a session compares its expiry with the current time, so it is always request-time work.
  await connection();
  const { sessionCookieName, sessionSecret } = env();
  const sealed = (await cookies()).get(sessionCookieName)?.value;
  if (!sealed) return null;
  try {
    const session = await unsealData<Partial<Session>>(sealed, { password: sessionSecret });
    if (!session.accessToken || !session.expiresAt) return null;
    return new Date(session.expiresAt) > new Date() ? (session as Session) : null;
  } catch {
    return null; // tampered or sealed with an old secret
  }
}

/** Only callable from a Server Action or Route Handler. */
export async function writeSession(session: Session): Promise<void> {
  const { sessionCookieName, sessionSecret, appEnv } = env();
  const seconds = Math.max(0, Math.floor((new Date(session.expiresAt).getTime() - Date.now()) / 1000));
  const sealed = await sealData(session, { password: sessionSecret, ttl: seconds });
  (await cookies()).set({
    name: sessionCookieName,
    value: sealed,
    httpOnly: true,
    secure: appEnv !== "development",
    sameSite: "lax",
    path: "/",
    maxAge: seconds,
  });
}

/** Only callable from a Server Action or Route Handler. */
export async function clearSession(): Promise<void> {
  (await cookies()).delete(env().sessionCookieName);
}
