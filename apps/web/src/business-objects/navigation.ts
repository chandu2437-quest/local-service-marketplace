/**
 * Only same-site paths may be used as a post-sign-in destination, so a crafted link
 * cannot send someone to another site (open redirect).
 */
export function safeNextPath(next: string | string[] | undefined, fallback = "/account"): string {
  const value = Array.isArray(next) ? next[0] : next;
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.includes("\\")) return fallback;
  try {
    const url = new URL(value, "http://localhost");
    return url.origin === "http://localhost" ? url.pathname + url.search : fallback;
  } catch {
    return fallback;
  }
}
