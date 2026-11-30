import { fieldKind, type FormValues, type InputField } from "./price-rules";

/** Input names used by the price preview form. */
export const previewInput = {
  field: (fieldKey: string) => `input.${fieldKey}`,
  addOn: "addOn",
};

/**
 * Turns what was typed into the preview form into the `inputs` object the API prices.
 * Blank answers are left out so the API can say which required ones are missing.
 */
export function buildScopeInputs(
  fields: InputField[] | null | undefined,
  values: FormValues,
): { inputs: Record<string, number | boolean | string>; errors: Record<string, string[]> } {
  const inputs: Record<string, number | boolean | string> = {};
  const errors: Record<string, string[]> = {};
  for (const field of fields ?? []) {
    if (!field.key) continue;
    const name = previewInput.field(field.key);
    const text = (values[name] ?? "").trim();
    const kind = fieldKind(field);
    if (kind === "flag") {
      inputs[field.key] = text !== "";
      continue;
    }
    if (text === "") continue;
    if (kind !== "number") {
      inputs[field.key] = text;
      continue;
    }
    const pattern = field.type === "integer" ? /^-?\d+$/ : /^-?\d+(\.\d+)?$/;
    if (pattern.test(text)) inputs[field.key] = Number(text);
    else errors[name] = [field.type === "integer" ? "Enter a whole number." : "Enter a number."];
  }
  return { inputs, errors };
}

/** Matches the API's `inputs.<key>` validation paths to the preview form's inputs. */
export function mapPreviewErrors(apiErrors: Record<string, string[]>): { fieldErrors: Record<string, string[]>; summary: string[] } {
  const fieldErrors: Record<string, string[]> = {};
  const summary: string[] = [];
  for (const [path, messages] of Object.entries(apiErrors)) {
    if (path.startsWith("inputs.")) fieldErrors[previewInput.field(path.slice("inputs.".length))] = messages;
    else summary.push(...messages);
  }
  return { fieldErrors, summary };
}
