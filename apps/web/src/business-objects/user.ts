import type { components } from "@/data-objects/api";

export type PlatformRole = components["schemas"]["PlatformRole"];
export type ProviderRole = components["schemas"]["ProviderRole"];

/** The signed-in person as the web app sees them. Never contains the access token. */
export type CurrentUser = {
  id: string;
  email: string;
  displayName: string;
  platformRole: PlatformRole;
  /** True when this session was started with two-step sign-in. */
  hasMfa: boolean;
  memberships: { providerId: string; role: ProviderRole }[];
};

export function isPlatformStaff(user: CurrentUser | null): boolean {
  return user?.platformRole === "Admin" || user?.platformRole === "Support";
}

export function isProviderMember(user: CurrentUser | null): boolean {
  return (user?.memberships.length ?? 0) > 0;
}

const roleLabels: Record<PlatformRole | ProviderRole, string> = {
  None: "Customer",
  Support: "Support",
  Admin: "Administrator",
  Staff: "Staff",
  Owner: "Owner",
};

export function roleLabel(role: PlatformRole | ProviderRole): string {
  return roleLabels[role];
}
