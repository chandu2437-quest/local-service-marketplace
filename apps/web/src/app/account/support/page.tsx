import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { caseKindLabel, caseStatusLabel, caseStatusTone, formatDateTime } from "@/business-objects/operations";
import { BackLink } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { listMyCases } from "@/managers/operations-manager";

export const metadata: Metadata = { title: "Your reports" };

export default function MyCasesPage() {
  return (
    <Page icon="inbox" tone="amber" title="Your reports" intro="Problems you reported to our support team, and what was decided.">
      <BackLink href="/account">Your account</BackLink>
      <Suspense
        fallback={
          <LoadingRegion label="Loading your reports">
            <Skeleton className="h-32" />
          </LoadingRegion>
        }
      >
        <MyCases />
      </Suspense>
    </Page>
  );
}

async function MyCases() {
  const cases = await listMyCases("/account/support");
  if (cases.length === 0)
    return (
      <EmptyState
        title="You have not reported anything"
        description="If something goes wrong with a booking, open the booking and choose Report a problem."
        action={<ButtonLink href="/account/bookings">Your bookings</ButtonLink>}
      />
    );
  return (
    <ul className="grid max-w-2xl gap-3">
      {cases.map((supportCase) => (
        <li key={supportCase.id} className="rounded-xl border border-border p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Link href={`/support/cases/${supportCase.id}`} className="inline-flex min-h-11 items-center font-semibold text-primary underline">
              {supportCase.reference}: {caseKindLabel(supportCase.kind)}
            </Link>
            <StatusBadge status={caseStatusLabel(supportCase.status)} tone={caseStatusTone(supportCase.status)} />
          </div>
          <p className="text-sm text-muted">
            Booking {supportCase.bookingReference}, {supportCase.serviceName} with {supportCase.providerName}. Reported {formatDateTime(supportCase.createdAtUtc)}.
          </p>
        </li>
      ))}
    </ul>
  );
}
