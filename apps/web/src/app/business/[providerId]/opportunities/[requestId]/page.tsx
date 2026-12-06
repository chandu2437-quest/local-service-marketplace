import type { Metadata } from "next";
import { Suspense } from "react";
import { formatDuration } from "@/business-objects/provider";
import { dateInDays, formatBudget, formatDate, formatDeadline, offerStatusLabel, offerStatusTone, type Opportunity } from "@/business-objects/request";
import { BackLink, NoBusinessAccess, noticeText } from "@/components/business/shared";
import { OfferForm, WithdrawOfferButton } from "@/components/request/forms";
import { ButtonLink } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Notice } from "@/components/ui/form";
import { Page } from "@/components/ui/page";
import { Price } from "@/components/ui/price";
import { PageSkeleton } from "@/components/ui/skeleton";
import { StatusBadge } from "@/components/ui/status-badge";
import { loadOrNoAccess } from "@/managers/action-support";
import { getProviderWorkspace } from "@/managers/provider-manager";
import { getOpportunity, requireRequestsEnabled } from "@/managers/request-manager";

export const metadata: Metadata = { title: "Customer request" };

const notices = {
  sent: "Your offer was sent. We email you if the customer accepts it.",
  "offer-withdrawn": "Your offer was withdrawn. You can send a different one.",
};

/** Why no offer can be sent, in the provider's terms. */
function closedReason(opportunity: Opportunity): string {
  switch (opportunity.status) {
    case "Accepted":
      return "The customer has accepted an offer and is booking it.";
    case "Booked":
      return "The customer booked an offer. This request is closed.";
    case "Withdrawn":
      return "The customer withdrew this request.";
    case "Expired":
      return "This request ran out of time.";
    default:
      return "You have an offer on this request.";
  }
}

export default function OpportunityPage(props: PageProps<"/business/[providerId]/opportunities/[requestId]">) {
  return (
    <Suspense fallback={<PageSkeleton label="Loading the request" />}>
      <OpportunityDetails {...props} />
    </Suspense>
  );
}

async function OpportunityDetails({ params, searchParams }: PageProps<"/business/[providerId]/opportunities/[requestId]">) {
  await requireRequestsEnabled();
  const [{ providerId, requestId }, query] = await Promise.all([params, searchParams]);
  const list = `/business/${providerId}/opportunities`;
  const path = `${list}/${requestId}`;
  const data = await loadOrNoAccess(async () => {
    const workspace = await getProviderWorkspace(providerId, path);
    return { workspace, opportunity: await getOpportunity(providerId, requestId, path) };
  });
  if (!data) return <NoBusinessAccess title="Customer request" />;
  const { workspace, opportunity } = data;
  const notice = noticeText(notices, query.notice);
  const budget = formatBudget(opportunity.budgetMin, opportunity.budgetMax, opportunity.currency);
  const offer = opportunity.offer;
  const mine = offer && (offer.status === "Sent" || offer.status === "Accepted") ? offer : null;
  const now = new Date();

  return (
    <Page title={`${opportunity.categoryName} in ${opportunity.city}`}>
      <BackLink href={list}>Requests from customers</BackLink>
      <div className="grid max-w-3xl gap-4">
        {notice ? <Notice>{notice}</Notice> : null}
        <Card>
          <h2 className="text-base font-semibold">What the customer needs</h2>
          <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
            <dt className="text-muted">Reference</dt>
            <dd className="font-medium">{opportunity.reference}</dd>
            <dt className="text-muted">Job</dt>
            <dd className="whitespace-pre-line">{opportunity.description}</dd>
            <dt className="text-muted">Area</dt>
            <dd>
              {opportunity.city}, {opportunity.region} {opportunity.postalCode}
            </dd>
            {opportunity.preferredDate ? (
              <>
                <dt className="text-muted">Preferred day</dt>
                <dd>{formatDate(opportunity.preferredDate)}</dd>
              </>
            ) : null}
            {budget ? (
              <>
                <dt className="text-muted">Budget</dt>
                <dd>{budget}</dd>
              </>
            ) : null}
            <dt className="text-muted">Answer by</dt>
            <dd>{formatDeadline(opportunity.respondByUtc, workspace.timeZoneId)}</dd>
          </dl>
          <p className="mt-3 text-sm text-muted">You see the area only. The address is shared once the customer has booked and paid.</p>
        </Card>

        {offer ? (
          <Card className="grid gap-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-base font-semibold">Your offer</h2>
              <StatusBadge status={offerStatusLabel(offer.status)} tone={offerStatusTone(offer.status)} />
            </div>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
              <dt className="text-muted">Price</dt>
              <dd className="font-semibold">
                <Price amount={offer.amount} currency={offer.currency} />
              </dd>
              <dt className="text-muted">Service</dt>
              <dd>
                {offer.serviceName}, about {formatDuration(offer.durationMinutes)}
              </dd>
              <dt className="text-muted">Included</dt>
              <dd className="whitespace-pre-line">{offer.included}</dd>
              {offer.exclusions ? (
                <>
                  <dt className="text-muted">Not included</dt>
                  <dd className="whitespace-pre-line">{offer.exclusions}</dd>
                </>
              ) : null}
              <dt className="text-muted">Valid until</dt>
              <dd>{formatDeadline(offer.validUntilUtc, workspace.timeZoneId)}</dd>
            </dl>
            {offer.status === "Accepted" ? (
              <p className="text-sm">
                {opportunity.status === "Booked"
                  ? "The customer booked and paid. The job is on your calendar."
                  : "The customer accepted your offer and still has to choose a time and pay. Nothing is booked yet."}
              </p>
            ) : null}
            {offer.status === "Sent" ? <WithdrawOfferButton providerId={providerId} requestId={requestId} offerId={offer.id} /> : null}
          </Card>
        ) : null}

        {opportunity.canOffer ? (
          <Card>
            <h2 className="text-base font-semibold">{offer ? "Send a different offer" : "Send an offer"}</h2>
            {workspace.myRole !== "Owner" ? (
              <p className="mt-2 text-sm">Only the owner of this business can send offers.</p>
            ) : opportunity.services.length === 0 ? (
              <div className="mt-2 grid gap-3">
                <p className="text-sm">You no longer have a published service of this kind, so you cannot send an offer.</p>
                <div>
                  <ButtonLink href={`/business/${providerId}/services`} variant="secondary">
                    Manage services
                  </ButtonLink>
                </div>
              </div>
            ) : (
              <div className="mt-3">
                <OfferForm
                  providerId={providerId}
                  requestId={requestId}
                  services={opportunity.services.map((service) => ({ value: service.id, label: `${service.name} (about ${formatDuration(service.durationMinutes)})` }))}
                  defaultValidUntil={dateInDays(now, 3)}
                  today={dateInDays(now, 1)}
                  lastDay={dateInDays(now, 13)}
                />
              </div>
            )}
          </Card>
        ) : !mine ? (
          <Card>
            <p className="text-sm">{closedReason(opportunity)}</p>
          </Card>
        ) : null}
      </div>
    </Page>
  );
}
