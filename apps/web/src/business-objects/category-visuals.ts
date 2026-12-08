import type { IconName, Tone } from "@/components/ui/icons";

/**
 * Picks an icon for a category from words in its name or address. Categories are data and
 * new ones appear without code changes, so anything unrecognised gets a neutral default.
 */
const iconRules: [RegExp, IconName][] = [
  [/clean|maid|housekeep/, "sparkles"],
  [/\bcars?\b|auto|detail|vehicle/, "car"], // whole word only: "lawn care" is not a car
  [/handy|repair|fix|plumb|electrical/, "wrench"],
  [/internet|wifi|broadband/, "wifi"],
  [/electric|power|energy/, "bolt"],
  [/lawn|garden|landscap|tree/, "leaf"],
  [/security|alarm/, "shield"],
  [/moving|movers|relocat/, "truck"],
  [/cater|food|chef/, "utensils"],
  [/photo|camera|video/, "camera"],
  [/home|house/, "home"],
];

export function categoryIcon(slug: string, name: string): IconName {
  const text = `${slug} ${name}`.toLowerCase();
  return iconRules.find(([pattern]) => pattern.test(text))?.[1] ?? "sparkles";
}

const palette: Tone[] = ["teal", "sky", "amber", "violet", "rose"];

/** A stable colour per position, so neighbouring cards differ. */
export function categoryTone(index: number): Tone {
  return palette[index % palette.length];
}
