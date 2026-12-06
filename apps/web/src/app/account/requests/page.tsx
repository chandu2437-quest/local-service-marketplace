import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { requestStatusLabel, requestStatusTone } from "@/business-objects/request";
import { BackLink } from "@/components/business/shared";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Page } from "@/components/ui/page";
import { LoadingRegion, Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { listMyRequests, requireRequestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Your requests" };

export default function MyRequestsPage() {
  return (
    <Page icon="search" tone="teal" title="Your requests">
      <BackLink href="/account">Your account</BackLink>
      <Suspense
        fallback={
          <LoadingRegion label="Loading your requests">
            <Skeleton className="h-40" />
          </LoadingRegion>
        }
      >
        <Requests />
      </Suspense>
    </Page>
  );
}

async function Requests() {
  await requireRequestsEnabled();
  const requests = await listMyRequests("/account/requests");
  if (requests.length === 0)
    return (
      <EmptyState
        title="No requests yet"
        description="Need something that has no instant price? Describe the job and nearby providers send you offers."
        action={<ButtonLink href="/requests/new">Post a request</ButtonLink>}
      />
    );
  return (
    <div className="grid gap-4">
      <div>
        <ButtonLink href="/requests/new" variant="secondary">
          Post a request
        </ButtonLink>
      </div>
      <ul aria-label="Your requests" className="grid gap-3">
        {requests.map((request) => {
          const open = request.offers.filter((offer) => offer.status === "Sent").length;
          return (
            <li key={request.id}>
              <Card className="flex flex-wrap items-center justify-between gap-3">
                <div className="grid gap-1">
                  <h2 className="text-base">
                    <Link href={`/requests/${request.id}`} className="font-semibold underline decoration-border underline-offset-4 hover:decoration-primary">
                      {request.categoryName} in {request.city}
                    </Link>
                  </h2>
                  <p className="text-sm text-muted">
                    {request.reference}
                    {open > 0 ? ` · ${open} ${open === 1 ? "offer" : "offers"} to compare` : ""}
                  </p>
                </div>
                <StatusBadge status={requestStatusLabel(request.status)} tone={requestStatusTone(request.status)} />
              </Card>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
