import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { formatBudget, formatDate, formatDeadline, offerStatusLabel, offerStatusTone } from "@/business-objects/request";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { DismissOpportunityButton } from "@/components/request/forms";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { getProviderWorkspace } from "@/managers/provider-manager";
import { listOpportunities, requireRequestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Requests from customers" };

const notices = { dismissed: "That request was removed from your list." };

export default function OpportunitiesPage(props: PageProps<"/business/[providerId]/opportunities">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading requests from customers" />}>
      <Opportunities {...props} />
    </Suspense>
  );
}

async function Opportunities({ params, searchParams }: PageProps<"/business/[providerId]/opportunities">) {
  await requireRequestsEnabled();
  const [{ providerId }, query] = await Promise.all([params, searchParams]);
  const path = `/business/${providerId}/opportunities`;
  const data = await loadOrNoAccess(async () => {
    const workspace = await getProviderWorkspace(providerId, path);
    return { workspace, opportunities: await listOpportunities(providerId, path) };
  });
  if (!data) return <NoBusinessAccess title="Requests from customers" />;
  const { workspace, opportunities } = data;
  const notice = noticeText(notices, query.notice);
  const fresh = opportunities.filter((opportunity) => !opportunity.offer && opportunity.canOffer);
  const answered = opportunities.filter((opportunity) => opportunity.offer);

  return (
    <Page
      title="Requests from customers"
      intro={`${workspace.displayName}. Customers nearby describe a job and a few businesses are invited to offer a price. You never see who asked until they book.`}
    >
      <BackLink href={`/business/${providerId}`}>{workspace.displayName}</BackLink>
      <div className="grid gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <section aria-labelledby="new-heading" className="grid gap-3">
          <h2 id="new-heading" className="text-lg font-semibold">
            Waiting for your offer
          </h2>
          {fresh.length === 0 ? (
            <EmptyState title="No new requests" description="When a customer near you asks for something you offer, it appears here and we email the owner." />
          ) : (
            <ul aria-label="Requests waiting for your offer" className="grid gap-3">
              {fresh.map((opportunity) => {
                const budget = formatBudget(opportunity.budgetMin, opportunity.budgetMax, opportunity.currency);
                return (
                  <li key={opportunity.requestId}>
                    <Card className="grid gap-3">
                      <div>
                        <h3 className="text-base font-semibold">
                          {opportunity.categoryName} in {opportunity.city} {opportunity.postalCode}
                        </h3>
                        <p className="text-sm text-muted">
                          {[
                            opportunity.reference,
                            budget ? `Budget ${budget}` : null,
                            opportunity.preferredDate ? `Wanted ${formatDate(opportunity.preferredDate)}` : null,
                            `Answer by ${formatDeadline(opportunity.respondByUtc, workspace.timeZoneId)}`,
                          ]
                            .filter(Boolean)
                            .join(" · ")}
                        </p>
                      </div>
                      <p className="line-clamp-3 whitespace-pre-line text-sm">{opportunity.description}</p>
                      <div className="flex flex-wrap items-start gap-3">
                        <ButtonLink href={`${path}/${opportunity.requestId}`} aria-label={`Send an offer for ${opportunity.reference}`}>
                          Send an offer
                        </ButtonLink>
                        <DismissOpportunityButton providerId={providerId} requestId={opportunity.requestId} subject={opportunity.reference} />
                      </div>
                    </Card>
                  </li>
                );
              })}
            </ul>
          )}
        </section>

        {answered.length > 0 ? (
          <section aria-labelledby="answered-heading" className="grid gap-3">
            <h2 id="answered-heading" className="text-lg font-semibold">
              Your offers
            </h2>
            <ul aria-label="Your offers" className="grid gap-3">
              {answered.map((opportunity) => (
                <li key={opportunity.requestId}>
                  <Card className="flex flex-wrap items-center justify-between gap-3">
                    <div className="grid gap-1">
                      <h3 className="text-base">
                        <Link href={`${path}/${opportunity.requestId}`} className="font-semibold underline decoration-border underline-offset-4 hover:decoration-primary">
                          {opportunity.categoryName} in {opportunity.city} {opportunity.postalCode}
                        </Link>
                      </h3>
                      <p className="text-sm text-muted">
                        {opportunity.reference} · <Price amount={opportunity.offer!.amount} currency={opportunity.offer!.currency} />
                      </p>
                    </div>
                    <StatusBadge status={offerStatusLabel(opportunity.offer!.status)} tone={offerStatusTone(opportunity.offer!.status)} />
                  </Card>
                </li>
              ))}
            </ul>
          </section>
        ) : null}
      </div>
    </Page>
  );
}
