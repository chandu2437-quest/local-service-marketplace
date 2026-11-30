import "server-only";
import createClient from "openapi-fetch";
import { env } from "@/config/env";
import type { paths } from "@/data-objects/api";

/** A failed API call, carrying the stable error code from the API's ProblemDetails. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fieldErrors?: Record<string, string[]>,
    /** Other machine-readable members of the problem response, for example `method`. */
    readonly details: Record<string, unknown> = {},
  ) {
    super(message);
    this.name = "ApiError";
  }
}

type Problem = { status?: number; detail?: string; title?: string; code?: string; errors?: Record<string, string[]> };

/** Typed client for the Marketplace API. Called from the server only; the token never reaches the browser. */
export function marketplaceApi(accessToken?: string) {
  return createClient<paths>({
    baseUrl: env().apiBaseUrl,
    headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : undefined,
  });
}

/** Unwraps an openapi-fetch result, turning problem responses and network failures into ApiError. */
export async function unwrap<T>(
  call: Promise<{ data?: T; error?: unknown; response: Response }>,
): Promise<T> {
  let result: Awaited<typeof call>;
  try {
    result = await call;
  } catch {
    throw new ApiError(503, "api.unreachable", "The service is temporarily unavailable. Please try again.");
  }
  if (result.response.ok) return result.data as T;
  const problem = (result.error ?? {}) as Problem;
  throw new ApiError(
    result.response.status,
    problem.code ?? "server.unexpected",
    problem.detail ?? problem.title ?? "Something went wrong. Please try again.",
    problem.errors,
    problem as Record<string, unknown>,
  );
}
