/** Runs once when the server starts: refuse to serve with incomplete configuration. */
export async function register() {
  const { env } = await import("@/config/env");
  env();
}
