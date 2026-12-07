import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { dealStateLabel, dealStateTone, formatDayIn } from "@/business-objects/growth";
import { dateInDays } from "@/business-objects/request";
import { DealForm, EndDealButton } from "@/components/growth/forms";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { PageSkeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/ui/states";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { requireUser } from "@/managers/auth-manager";
import { dealsEnabled, listProviderDeals } from "@/managers/growth-manager";
import { getProviderWorkspace, listProviderServices } from "@/managers/provider-manager";

export const metadata: Metadata = { title: "Deals" };

const notices = {
  created: "Your deal is running. Customers now see the lower price.",
  ended: "The deal has ended. Prices are back to normal; prices customers already saved keep the deal until they expire.",
};

export default function DealsPage(props: PageProps<"/business/[providerId]/deals">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading your deals" />}>
      <Deals {...props} />
    </Suspense>
  );
}

async function Deals({ params, searchParams }: PageProps<"/business/[providerId]/deals">) {
  const { providerId } = await params;
  const here = `/business/${providerId}/deals`;
  await requireUser(here);
  if (!dealsEnabled()) notFound();
  const workspace = await loadOrNoAccess(() => getProviderWorkspace(providerId, here));
  if (!workspace) return <NoBusinessAccess title="Deals" />;
  const [deals, services] = await Promise.all([listProviderDeals(providerId, here), listProviderServices(providerId, here)]);
  const notice = noticeText(notices, (await searchParams).notice);
  const isOwner = workspace.myRole === "Owner";
  const busy = new Set(deals.filter((deal) => deal.state !== "Ended").map((deal) => deal.serviceId));
  // A deal needs a published service with a price that has no deal yet.
  const eligible = services.filter((service) => service.status === "Published" && service.startingAmount !== null && !busy.has(service.id));
  const tomorrow = dateInDays(new Date(), 1);

  return (
    <Page icon="sparkles" tone="amber" title="Deals" intro="A deal takes a percentage off one service for a limited time. Customers see it as a line in every price for that service.">
      <BackLink href={`/business/${providerId}`}>{workspace.displayName}</BackLink>
      <div className="grid max-w-3xl gap-6">
        {notice ? <Notice>{notice}</Notice> : null}

        <section aria-labelledby="your-deals-heading">
          <h2 id="your-deals-heading" className="text-lg font-semibold">
            Your deals
          </h2>
          <div className="mt-3">
            {deals.length === 0 ? (
              <EmptyState title="No deals yet" description="Start one below to give customers a reason to book now." />
            ) : (
              <ul className="grid gap-3">
                {deals.map((deal) => (
                  <li key={deal.id} className="rounded-xl border border-border p-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <h3 className="text-base font-semibold">
                        {deal.title}: {deal.percentOff}% off {deal.serviceName}
                      </h3>
                      <StatusBadge status={dealStateLabel(deal.state)} tone={dealStateTone(deal.state)} />
                    </div>
                    <p className="mt-1 text-sm text-muted">
                      {formatDayIn(deal.startsAtUtc, workspace.timeZoneId)} to {formatDayIn(new Date(new Date(deal.endsAtUtc).getTime() - 1000).toISOString(), workspace.timeZoneId)}
                    </p>
                    {isOwner && deal.state !== "Ended" ? (
                      <div className="mt-3">
                        <EndDealButton providerId={providerId} dealId={deal.id} subject={`${deal.title} for ${deal.serviceName}`} />
                      </div>
                    ) : null}
                  </li>
                ))}
              </ul>
            )}
          </div>
        </section>

        {isOwner ? (
          <Card>
            <h2 className="text-base font-semibold">Start a deal</h2>
            {eligible.length === 0 ? (
              <p className="mt-2 text-sm text-muted">
                A deal needs a published service with a price that has no deal yet. Services priced by quote cannot have one.
              </p>
            ) : (
              <div className="mt-3">
                <DealForm
                  providerId={providerId}
                  timeZone={workspace.timeZoneId}
                  minDate={tomorrow}
                  services={eligible.map((service) => ({ value: service.id, label: service.name }))}
                />
              </div>
            )}
          </Card>
        ) : (
          <p className="text-sm text-muted">Only the owner of this business can start or end deals.</p>
        )}
      </div>
    </Page>
  );
}
