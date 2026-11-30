import type { components } from "@/data-objects/api";

export type Category = components["schemas"]["CategoryResponse"];

/** Bookable categories first, then coming-soon ones, keeping the API's order within each group. */
export function groupCategories(categories: Category[]): { available: Category[]; comingSoon: Category[] } {
  return {
    available: categories.filter((category) => category.status === "Active"),
    comingSoon: categories.filter((category) => category.status === "ComingSoon"),
  };
}
