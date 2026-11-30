import type { components } from "@/data-objects/api";
import { toInt } from "./money";

export type ProviderStatus = components["schemas"]["ProviderStatus"];
export type VerificationStatus = components["schemas"]["VerificationStatus"];
export type ServiceArea = components["schemas"]["ServiceAreaResponse"];
export type Onboarding = components["schemas"]["ProviderOnboardingResponse"];
export type ProviderWorkspace = components["schemas"]["ProviderWorkspaceResponse"];

/** What a listing status means for the business, in plain language. */
export function providerStatusExplanation(status: ProviderStatus, verificationStatus?: VerificationStatus): string {
  switch (status) {
    case "Draft":
      return verificationStatus === "Rejected"
        ? "Your business was not approved. Read the reason below, update your details and submit again."
        : "Your business is not visible to customers yet. Finish the steps below, then submit it for review.";
    case "PendingReview":
      return "We are reviewing your business. You will be able to take bookings once it is approved.";
    case "Active":
      return "Your business is live. Customers can find your storefront and services.";
    case "Suspended":
      return "Your business is suspended and hidden from customers. Contact support to find out what to do next.";
  }
}

const stepPaths: Record<string, string> = {
  profile: "profile",
  serviceArea: "service-area",
  verification: "verification",
  services: "services",
};

/** Where an onboarding step is completed. Unknown steps lead back to the dashboard. */
export function onboardingStepHref(providerId: string, stepKey: string): string {
  const path = stepPaths[stepKey];
  return path ? `/business/${providerId}/${path}` : `/business/${providerId}`;
}

/** Service radius in whole kilometres, as the service-area form asks for it. */
export function radiusKm(area: Pick<ServiceArea, "serviceRadiusMeters">): number {
  return Math.round(toInt(area.serviceRadiusMeters) / 1000);
}

/** "Irving, TX and up to 20 km around". */
export function formatServiceArea(area: ServiceArea): string {
  return `${area.city}, ${area.region} and up to ${radiusKm(area)} km around`;
}

/** Inventory label for a category card: "3 providers", "1 provider" or a friendly zero. */
export function providerCountLabel(count: number | string): string {
  const total = toInt(count);
  if (total <= 0) return "Providers joining soon";
  return total === 1 ? "1 provider" : `${total} providers`;
}

/** "2 hr 30 min", "45 min". */
export function formatDuration(minutes: number | string): string {
  const total = toInt(minutes);
  const hours = Math.floor(total / 60);
  const rest = total % 60;
  if (hours === 0) return `${rest} min`;
  return rest === 0 ? `${hours} hr` : `${hours} hr ${rest} min`;
}

export type ModerationIntent = "approve" | "reject" | "suspend" | "reinstate";

/** The moderation actions that make sense for a listing in this state. */
export function moderationIntents(status: ProviderStatus): ModerationIntent[] {
  switch (status) {
    case "PendingReview":
      return ["approve", "reject"];
    case "Active":
      return ["suspend"];
    case "Suspended":
      return ["reinstate"];
    default:
      return [];
  }
}
