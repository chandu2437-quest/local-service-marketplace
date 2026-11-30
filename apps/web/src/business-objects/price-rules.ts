import type { components } from "@/data-objects/api";
import { minorToInput, moneyProblem, parseMoney, toInt } from "./money";

export type InputField = components["schemas"]["InputFieldDefinition"];
export type PriceRules = components["schemas"]["PriceRules"];
export type PriceAdjustment = components["schemas"]["PriceAdjustment"];

/** How a category input can affect a price. Text answers never do. */
export type FieldKind = "number" | "flag" | "choice" | "text";

export function fieldKind(field: Pick<InputField, "type">): FieldKind {
  switch (field.type) {
    case "integer":
    case "decimal":
      return "number";
    case "boolean":
      return "flag";
    case "choice":
      return "choice";
    default:
      return "text";
  }
}

/** Input names used by the service editor's pricing section. */
export const priceInput = {
  base: "basePrice",
  minimum: "minimumPrice",
  unit: (fieldKey: string) => `unit.${fieldKey}`,
  /** Units already covered by the base price. Kept as saved; the editor does not change it. */
  included: (fieldKey: string) => `included.${fieldKey}`,
  flag: (fieldKey: string) => `flag.${fieldKey}`,
  option: (fieldKey: string, optionValue: string) => `option.${fieldKey}.${optionValue}`,
  /** Comma-separated row ids, in the order shown. */
  addOnRows: "addOnRows",
  addOnLabel: (row: string) => `addOnLabel.${row}`,
  addOnPrice: (row: string) => `addOnPrice.${row}`,
  addOnKey: (row: string) => `addOnKey.${row}`,
};

export type FormValues = Record<string, string>;

const fieldsOf = (fields: InputField[] | null | undefined) => (fields ?? []).filter((field) => field.key);
const optionsOf = (field: InputField) => (field.options ?? []).filter((option) => option.value);

/** A stable identifier for an add-on, made from its label: "Inside oven" -> "inside-oven". */
export function addOnKey(label: string, taken: ReadonlySet<string> = new Set()): string {
  const base =
    label
      .toLowerCase()
      .normalize("NFKD")
      .replace(/[^a-z0-9]+/g, "-")
      .replace(/^-+|-+$/g, "")
      .slice(0, 36)
      .replace(/-+$/, "") || "add-on";
  let key = base;
  for (let n = 2; taken.has(key); n++) key = `${base}-${n}`;
  return key;
}

/** Saved price rules as editor form values. Missing rules give an empty form. */
export function rulesToFormValues(
  rules: PriceRules | null | undefined,
  fields: InputField[] | null | undefined,
): { values: FormValues; addOnRows: string[] } {
  const values: FormValues = {};
  if (!rules) return { values, addOnRows: [] };

  values[priceInput.base] = minorToInput(rules.baseAmount);
  if (rules.minimumAmount !== null && rules.minimumAmount !== undefined)
    values[priceInput.minimum] = minorToInput(rules.minimumAmount);

  const byKey = new Map(fieldsOf(fields).map((field) => [field.key!, field]));
  for (const adjustment of rules.adjustments ?? []) {
    const field = adjustment.field ? byKey.get(adjustment.field) : undefined;
    if (!field) continue;
    const key = field.key!;
    if (adjustment.kind === "perUnit") {
      values[priceInput.unit(key)] = minorToInput(adjustment.amount ?? 0);
      if (adjustment.includedUnits !== null && adjustment.includedUnits !== undefined)
        values[priceInput.included(key)] = String(adjustment.includedUnits);
    } else if (adjustment.kind === "flag") {
      values[priceInput.flag(key)] = minorToInput(adjustment.amount ?? 0);
    } else if (adjustment.kind === "option") {
      for (const [option, amount] of Object.entries(adjustment.optionAmounts ?? {}))
        if (toInt(amount) !== 0) values[priceInput.option(key, option)] = minorToInput(amount);
    }
  }

  const addOnRows = (rules.addOns ?? []).map((addOn, index) => {
    const row = String(index);
    values[priceInput.addOnKey(row)] = addOn.key ?? "";
    values[priceInput.addOnLabel(row)] = addOn.label ?? "";
    values[priceInput.addOnPrice(row)] = minorToInput(addOn.amount);
    return row;
  });
  values[priceInput.addOnRows] = addOnRows.join(",");
  return { values, addOnRows };
}

export type RulesFromForm = {
  rules: PriceRules;
  /** Problems found before calling the API, keyed by input name. */
  errors: Record<string, string[]>;
  /** The editor row behind each entry of `rules.addOns`, for mapping API errors back. */
  addOnRows: string[];
};

/**
 * Editor form values as price rules. Adjustments follow the category's field order and
 * blank or zero prices are left out, so the result is the same however the form was filled in.
 */
export function formValuesToRules(values: FormValues, fields: InputField[] | null | undefined, currency: string): RulesFromForm {
  const errors: Record<string, string[]> = {};
  const read = (name: string) => (values[name] ?? "").trim();

  /** Reads an optional price: blank gives null. */
  const optional = (name: string, allowNegative = false): number | null => {
    if (read(name) === "") return null;
    const parsed = parseMoney(read(name), { allowNegative });
    if (parsed.ok) return parsed.amount;
    errors[name] = [moneyProblem(parsed.reason)];
    return null;
  };

  let baseAmount = 0;
  const base = parseMoney(read(priceInput.base));
  if (base.ok) baseAmount = base.amount;
  else errors[priceInput.base] = [base.reason === "empty" ? "Enter a base price. Use 0 if the price comes only from the options below." : moneyProblem(base.reason)];

  const minimumAmount = optional(priceInput.minimum);

  const adjustments: PriceAdjustment[] = [];
  for (const field of fieldsOf(fields)) {
    const key = field.key!;
    const kind = fieldKind(field);
    if (kind === "number") {
      const amount = optional(priceInput.unit(key));
      if (!amount) continue;
      const included = read(priceInput.included(key));
      const adjustment: PriceAdjustment = { field: key, kind: "perUnit", amount };
      if (/^\d+(\.\d+)?$/.test(included)) adjustment.includedUnits = Number(included);
      adjustments.push(adjustment);
    } else if (kind === "flag") {
      const amount = optional(priceInput.flag(key));
      if (amount) adjustments.push({ field: key, kind: "flag", amount });
    } else if (kind === "choice") {
      const optionAmounts: Record<string, number> = {};
      for (const option of optionsOf(field)) {
        const amount = optional(priceInput.option(key, option.value!), true);
        if (amount) optionAmounts[option.value!] = amount;
      }
      if (Object.keys(optionAmounts).length > 0) adjustments.push({ field: key, kind: "option", optionAmounts });
    }
  }

  const addOns: NonNullable<PriceRules["addOns"]> = [];
  const addOnRows: string[] = [];
  const rows = read(priceInput.addOnRows).split(",").map((row) => row.trim()).filter(Boolean);
  // Saved keys are kept so an add-on stays the same add-on when its label is reworded.
  const taken = new Set(rows.map((row) => read(priceInput.addOnKey(row))).filter(Boolean));
  for (const row of rows) {
    const label = read(priceInput.addOnLabel(row));
    const price = read(priceInput.addOnPrice(row));
    if (label === "" && price === "") continue;
    if (label === "") errors[priceInput.addOnLabel(row)] = ["Enter a name for this add-on."];
    const parsed = parseMoney(price);
    if (!parsed.ok) errors[priceInput.addOnPrice(row)] = [moneyProblem(parsed.reason)];
    let key = read(priceInput.addOnKey(row));
    if (key === "") {
      key = addOnKey(label, taken);
      taken.add(key);
    }
    addOns.push({ key, label, amount: parsed.ok ? parsed.amount : 0 });
    addOnRows.push(row);
  }

  const rules: PriceRules = { currency, baseAmount, adjustments, addOns };
  if (minimumAmount !== null) rules.minimumAmount = minimumAmount;
  return { rules, errors, addOnRows };
}

/**
 * Matches the API's validation paths (for example `priceRules.adjustments[0].amount`) to the
 * editor's inputs. Anything that cannot be matched goes into `summary`.
 */
export function mapServiceErrors(
  apiErrors: Record<string, string[]>,
  sent: Pick<RulesFromForm, "rules" | "addOnRows"> | null,
): { fieldErrors: Record<string, string[]>; summary: string[] } {
  const fieldErrors: Record<string, string[]> = {};
  const summary: string[] = [];
  const add = (name: string, messages: string[]) => (fieldErrors[name] = [...(fieldErrors[name] ?? []), ...messages]);
  const direct: Record<string, string> = {
    name: "name",
    description: "description",
    durationMinutes: "durationMinutes",
    "priceRules.baseAmount": priceInput.base,
    "priceRules.minimumAmount": priceInput.minimum,
  };

  for (const [path, messages] of Object.entries(apiErrors)) {
    if (direct[path]) {
      add(direct[path], messages);
      continue;
    }
    const adjustment = /^priceRules\.adjustments\[(\d+)\]\.(\w+)(?:\.(.+))?$/.exec(path);
    const sentAdjustment = adjustment ? sent?.rules.adjustments?.[Number(adjustment[1])] : undefined;
    if (adjustment && sentAdjustment?.field) {
      const [, , property, option] = adjustment;
      if (property === "optionAmounts" && option) {
        add(priceInput.option(sentAdjustment.field, option), messages);
        continue;
      }
      if (sentAdjustment.kind === "perUnit" && property !== "includedUnits") {
        add(priceInput.unit(sentAdjustment.field), messages);
        continue;
      }
      if (sentAdjustment.kind === "flag") {
        add(priceInput.flag(sentAdjustment.field), messages);
        continue;
      }
    }
    const addOn = /^priceRules\.addOns\[(\d+)\]\.(key|label|amount)$/.exec(path);
    const row = addOn ? sent?.addOnRows[Number(addOn[1])] : undefined;
    if (addOn && row !== undefined) {
      add(addOn[2] === "amount" ? priceInput.addOnPrice(row) : priceInput.addOnLabel(row), messages);
      continue;
    }
    summary.push(...messages);
  }
  return { fieldErrors, summary };
}
