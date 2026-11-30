import type { Metadata } from "next";
import { Suspense } from "react";
import { isPlatformStaff } from "@/business-objects/user";
import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { listProvidersForAdmin } from "@/managers/admin-manager";
import { requireUser } from "@/managers/auth-manager";

export const metadata: Metadata = { title: "Admin console" };

export default function AdminPage() {
  return (
    <Page title="Admin console" intro="Providers on the platform and their verification status.">
      <Suspense
        fallback={
          <LoadingRegion label="Loading providers">
            <Skeleton className="h-48" />
          </LoadingRegion>
        }
      >
        <Providers />
      </Suspense>
    </Page>
  );
}

async function Providers() {
  const user = await requireUser("/admin");
  // The API enforces this too; here it only decides what to show.
  if (!isPlatformStaff(user))
    return (
      <EmptyState
        title="You don't have access to the admin console"
        description="This area is for platform administrators and support staff."
        action={<ButtonLink href="/">Go to home</ButtonLink>}
      />
    );

  const providers = await listProvidersForAdmin("/admin");
  if (providers.length === 0) return <EmptyState title="No providers yet" />;

  return (
    // Focusable so keyboard users can scroll the table sideways on small screens.
    <div
      role="region"
      aria-label="Providers table"
      tabIndex={0}
      className="overflow-x-auto rounded-xl border border-border"
    >
      <table className="w-full min-w-[36rem] text-left text-sm">
        <caption className="sr-only">Providers and their verification status</caption>
        <thead className="bg-surface text-muted">
          <tr>
            <th scope="col" className="px-4 py-3 font-medium">Provider</th>
            <th scope="col" className="px-4 py-3 font-medium">Type</th>
            <th scope="col" className="px-4 py-3 font-medium">Listing</th>
            <th scope="col" className="px-4 py-3 font-medium">Verification</th>
          </tr>
        </thead>
        <tbody>
          {providers.map((provider) => (
            <tr key={provider.id} className="border-t border-border">
              <th scope="row" className="px-4 py-3 font-medium">{provider.displayName}</th>
              <td className="px-4 py-3 capitalize">{provider.typeKey}</td>
              <td className="px-4 py-3"><StatusBadge status={provider.status} /></td>
              <td className="px-4 py-3"><StatusBadge status={provider.verificationStatus} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
