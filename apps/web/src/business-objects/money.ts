/**
 * Money is whole minor units (cents) plus a currency code, exactly as the API sends it.
 * Nothing here uses floating point: amounts are parsed and printed digit by digit.
 */

/** The API's upper limit for any single amount (100,000.00). */
export const maxAmountMinor = 100_000_00;

/** The generated API types allow integers as numbers or numeric strings. */
export function toInt(value: number | string | null | undefined): number {
  if (value === null || value === undefined || value === "") return 0;
  const parsed = typeof value === "number" ? value : Number(value);
  return Number.isSafeInteger(parsed) ? parsed : 0;
}

function minorDigits(currency: string): number {
  return new Intl.NumberFormat("en-US", { style: "currency", currency }).resolvedOptions().maximumFractionDigits ?? 2;
}

/** "7000" minor units -> "70.00", exactly. */
function toDecimalString(amountMinor: number, digits: number): string {
  const negative = amountMinor < 0;
  const text = String(Math.abs(amountMinor)).padStart(digits + 1, "0");
  const whole = digits === 0 ? text : text.slice(0, -digits);
  const fraction = digits === 0 ? "" : `.${text.slice(-digits)}`;
  return `${negative ? "-" : ""}${whole}${fraction}`;
}

/** Formats minor units for display, for example 7000 USD -> "$70.00". */
export function formatMoney(amountMinor: number | string, currency: string): string {
  const format = new Intl.NumberFormat("en-US", { style: "currency", currency });
  // A decimal string is formatted exactly; a JavaScript number would go through binary floating point.
  return format.format(toDecimalString(toInt(amountMinor), minorDigits(currency)) as unknown as number);
}

/** Minor units as the text a person would type into a price box: 7000 -> "70.00". */
export function minorToInput(amountMinor: number | string): string {
  return toDecimalString(toInt(amountMinor), 2);
}

export type MoneyParse =
  | { ok: true; amount: number }
  | { ok: false; reason: "empty" | "invalid" | "negative" | "tooLarge" };

/**
 * Reads a typed price such as "70", "$70.5", "1,250.00" or "-10" into minor units.
 * At most two decimal places; negative values only when `allowNegative` is set.
 */
export function parseMoney(text: string, options: { allowNegative?: boolean } = {}): MoneyParse {
  const cleaned = text.trim().replace(/^(-?)\$/, "$1").replace(/,(?=\d{3}(\D|$))/g, "");
  if (cleaned === "") return { ok: false, reason: "empty" };
  const match = /^(-?)(?:(\d+)(?:\.(\d{0,2}))?|\.(\d{1,2}))$/.exec(cleaned);
  if (!match) return { ok: false, reason: "invalid" };
  const [, sign, whole = "0", fractionA, fractionB] = match;
  if (whole.replace(/^0+/, "").length > 9) return { ok: false, reason: "tooLarge" };
  const fraction = (fractionA ?? fractionB ?? "").padEnd(2, "0");
  const magnitude = Number.parseInt(whole, 10) * 100 + Number.parseInt(fraction, 10);
  if (magnitude > maxAmountMinor) return { ok: false, reason: "tooLarge" };
  if (sign === "-" && magnitude !== 0 && !options.allowNegative) return { ok: false, reason: "negative" };
  return { ok: true, amount: sign === "-" && magnitude !== 0 ? -magnitude : magnitude };
}

/** A plain-language message for a price that could not be read. */
export function moneyProblem(reason: Exclude<MoneyParse, { ok: true }>["reason"]): string {
  switch (reason) {
    case "empty":
      return "Enter a price.";
    case "negative":
      return "Enter a price of 0 or more.";
    case "tooLarge":
      return "Enter a price of 100,000.00 or less.";
    default:
      return "Enter a price in dollars and cents, for example 45 or 45.50.";
  }
}
