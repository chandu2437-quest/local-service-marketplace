import "server-only";
import { notFound } from "next/navigation";
import type { ActionState } from "@/business-objects/form-state";
import { ApiError } from "@/external-services/marketplace-api";

/** One trimmed form value. */
export const text = (formData: FormData, name: string) => String(formData.get(name) ?? "").trim();

/** Everything typed into a form, so a failed attempt can show it again. */
export function formValues(formData: FormData): Record<string, string> {
  const values: Record<string, string> = {};
  for (const [name, value] of formData.entries())
    if (typeof value === "string" && !name.startsWith("$")) values[name] = value;
  return values;
}

/**
 * Turns a failed API call into what the form shows: messages for inputs the form has
 * (`fields`, named as the API names them), everything else in a summary at the top.
 */
export function failure(error: unknown, values: Record<string, string>, fields: string[] = []): ActionState {
  if (!(error instanceof ApiError)) return { error: "Something went wrong. Please try again.", values };
  if (error.code === "resource.stale_version")
    return {
      error: "Someone else saved changes while you were editing. Reload the page to see the latest version, then make your changes again.",
      stale: true,
      values,
    };
  // Role checks are refused without an explanation, so give one.
  if (error.status === 403) return { error: "You don't have permission to do this.", values };
  if (!error.fieldErrors) return { error: error.message, values };

  const fieldErrors: Record<string, string[]> = {};
  const summary: string[] = [];
  for (const [path, messages] of Object.entries(error.fieldErrors)) {
    if (fields.includes(path)) fieldErrors[path] = messages;
    else summary.push(...messages);
  }
  // When nothing can be shown next to an input, lead with the API's own explanation.
  return { error: Object.keys(fieldErrors).length === 0 ? error.message : undefined, fieldErrors, summary, values };
}

/**
 * Loads data for a business or admin page. The API decides who may see what:
 * "not found" becomes the not-found page and "not allowed" becomes null so the
 * page can explain it. Other failures reach the error page.
 */
export async function loadOrNoAccess<T>(load: () => Promise<T>): Promise<T | null> {
  try {
    return await load();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 400)) notFound();
    if (error instanceof ApiError && error.status === 403) return null;
    throw error;
  }
}
